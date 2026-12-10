// K29 kapsam testi için gerçek controller ve servislerle çalışan, EF değişiklik izleyicili sentetik istek düzeneği kurar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SDS.Application.AiSuggestions;
using SDS.Application.AnswerKeys;
using SDS.Application.Bologna;
using SDS.Application.Grades;
using SDS.Application.LearningOutcomes;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure;
using SDS.Infrastructure.Persistence;
using Xunit;

namespace SDS.Tests;

internal sealed class ProtectedWriteInterceptor : SaveChangesInterceptor
{
    private static readonly Type[] ProtectedTypes =
    [
        typeof(ExamResult),
        typeof(GradeAdjustment),
        typeof(StudentQuestionScore),
        typeof(StudentMatch),
        typeof(ExamAnswerKey),
        typeof(ExamAnswerKeyVersion),
        typeof(GradingPolicyVersion),
        typeof(LearningOutcomeSetVersion),
        typeof(TermResult),
        typeof(CourseAssessmentPlanVersion),
        typeof(OpticalTemplateVersion)
    ];

    public List<string> ProtectedWrites { get; } = [];
    public int AuditAdds { get; private set; }

    public void Reset()
    {
        ProtectedWrites.Clear();
        AuditAdds = 0;
    }

    public IReadOnlyList<string> FindUnauditedWrites() => AuditAdds == 0 ? ProtectedWrites.Distinct().ToList() : [];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    private void Record(DbContext? context)
    {
        if (context is null) return;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (entry.Entity is AuditEntry)
            {
                if (entry.State == EntityState.Added) AuditAdds++;
                continue;
            }
            if (ProtectedTypes.Contains(entry.Entity.GetType())) ProtectedWrites.Add(entry.Entity.GetType().Name);
        }
    }
}

internal sealed class SwitchableUser : ICurrentUser
{
    public ICurrentUser? Inner { get; set; }

    public CurrentUser Get() => Inner?.Get() ?? new CurrentUser(null, null, []);
}

internal sealed record ActOutcome(int AuditEntriesAdded, IReadOnlyList<string> UnauditedProtectedWrites);

internal sealed class AuditScenarioHost : IAsyncDisposable
{
    public const string ClassNumberOne = "100000001";
    public const string ClassNumberTwo = "100000002";
    public const string ClassNumberThree = "100000003";

    private readonly ProtectedWriteInterceptor interceptor;
    private readonly SwitchableUser user;
    private readonly ServiceProvider provider;

    private AuditScenarioHost(AccessFixture fixture, ProtectedWriteInterceptor interceptor, SwitchableUser user, ServiceProvider provider)
    {
        Fixture = fixture;
        this.interceptor = interceptor;
        this.user = user;
        this.provider = provider;
    }

    public AccessFixture Fixture { get; }
    public SdsDbContext Context => Fixture.Context;
    public ActOutcome? Outcome { get; private set; }

    public static async Task<AuditScenarioHost> CreateAsync()
    {
        var interceptor = new ProtectedWriteInterceptor();
        var fixture = await AccessFixture.CreateAsync(interceptor);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SdsDatabase"] = "Host=test",
            ["Jwt:Key"] = "test-anahtari-test-anahtari-test-anahtari-1234",
            ["Jwt:Issuer"] = "sds-test",
            ["Jwt:Audience"] = "sds-test",
            ["Bologna:DepartmentName"] = SDS.Infrastructure.Seeding.InstitutionDefaults.DepartmentName
        }).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddInfrastructure(configuration);
        services.RemoveAll<SdsDbContext>();
        services.RemoveAll<DbContextOptions<SdsDbContext>>();
        services.RemoveAll<DbContextOptions>();
        services.AddSingleton(fixture.Context);
        services.RemoveAll<IAiClient>();
        services.AddSingleton<IAiClient>(new FakeAiClient());
        services.RemoveAll<ILiveBolognaSource>();
        services.AddSingleton<ILiveBolognaSource>(new FakeLiveBolognaSource { Catalog = await BolognaFixtures.CatalogAsync("v1.json") });
        var user = new SwitchableUser();
        services.AddSingleton<ICurrentUser>(user);
        var host = new AuditScenarioHost(fixture, interceptor, user, services.BuildServiceProvider());
        host.As(AccessRole.DeanWhoIsStaff);
        return host;
    }

    public void As(AccessRole role) => user.Inner = Fixture.User(role);

    public Task AsThen(AccessRole role, Func<Task> action)
    {
        As(role);
        return action();
    }

    public void AsAnonymous() => user.Inner = null;

    public void AsUser(Guid userId) => user.Inner = new StaleClaimUser(userId, [RoleNames.Instructor]);

    public T Controller<T>() where T : ControllerBase
    {
        var controller = ActivatorUtilities.CreateInstance<T>(provider);
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        return controller;
    }

    public T Service<T>() where T : notnull => provider.GetRequiredService<T>();

    public async Task ActAsync<T>(Func<Task<ActionResult<T>>> call, bool requireOk = true)
    {
        var before = await Context.AuditEntries.AsNoTracking().CountAsync();
        interceptor.Reset();
        var result = await call();
        if (requireOk) Assert.IsType<OkObjectResult>(result.Result);
        var after = await Context.AuditEntries.AsNoTracking().CountAsync();
        Outcome = new ActOutcome(after - before, interceptor.FindUnauditedWrites());
    }

    public async Task<(Guid StudentOne, Guid StudentTwo, Guid StudentThree)> AddMatchedStudentsAsync(Guid? targetExamId = null)
    {
        var examId = targetExamId ?? Fixture.ExamId;
        var import = await Context.ExamImports.SingleAsync(item => item.ExamId == examId);
        var ids = new List<Guid>();
        var line = 0;
        foreach (var number in new[] { ClassNumberOne, ClassNumberTwo, ClassNumberThree })
        {
            line++;
            var student = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = number, FirstName = "Öğrenci", LastName = number, SourceFileName = "sinif.xlsx", RowNumber = line + 1 };
            var record = new OpticalExamRecord { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = number, StudentName = "ÖĞRENCİ", BookletType = "A", Answers = line == 3 ? "BA" : "AB", IsValid = true, LineNumber = line };
            Context.AddRange(student, record);
            Context.StudentMatches.Add(new StudentMatch { Id = Guid.NewGuid(), ExamId = examId, ImportedStudentId = student.Id, OpticalExamRecordId = record.Id, MatchType = StudentMatchType.Exact, Status = StudentMatchStatus.Matched, MatchedAt = DateTime.UtcNow, MatchedByUserId = Fixture.UserId(AccessRole.DeanWhoIsStaff) });
            ids.Add(student.Id);
        }
        var exam = await Context.Exams.SingleAsync(item => item.Id == examId);
        exam.MatchingCalculated = true;
        exam.MatchingConfirmed = true;
        await Context.SaveChangesAsync();
        return (ids[0], ids[1], ids[2]);
    }

    public async Task CompleteScoredExamAsync()
    {
        await AddScoredExamAsync();
        var outcomes = Service<ILearningOutcomeService>();
        var outcome = await outcomes.CreateOutcomeAsync(Fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Temel kavramları uygular" }, default);
        var request = new CompleteExamRequest
        {
            LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1, 2] }] }
        };
        await outcomes.CompleteExamAsync(Fixture.ExamId, request, default);
    }

    public async Task PrepareSubmittableAsync()
    {
        var exam = await Context.Exams.SingleAsync(item => item.Id == Fixture.ExamId);
        exam.Status = ExamStatus.Completed;
        Context.CourseAssessmentPlanVersions.Add(new CourseAssessmentPlanVersion { Id = Guid.NewGuid(), CourseId = Fixture.CourseId, VersionNo = 1, MidtermWeight = 100, Reason = "Test", CreatedAt = DateTime.UtcNow });
        await Context.SaveChangesAsync();
    }

    public async Task CompleteTermAsync()
    {
        await CompleteScoredExamAsync();
        var midterm = await Context.Exams.AsNoTracking().SingleAsync(item => item.Id == Fixture.ExamId);
        var final = new Exam
        {
            Id = Guid.NewGuid(),
            OpticalTemplateVersionId = midterm.OpticalTemplateVersionId,
            CourseId = midterm.CourseId,
            ExamType = ExamType.Final,
            EvaluationType = EvaluationType.MultipleChoice,
            CreatedAt = DateTime.UtcNow
        };
        var import = new ExamImport { Id = Guid.NewGuid(), ExamId = final.Id, OpticalFileName = "optik.txt", ClassListFileName = "sinif.xlsx", CreatedAt = DateTime.UtcNow };
        Context.AddRange(final, import);
        await Context.SaveChangesAsync();
        await AddMatchedStudentsAsync(final.Id);
        await Service<IAnswerKeyService>().UpdateAsync(final.Id, ScoringFixture.KeyRequest(100, 2, ("A", "AB")), default);
        await Service<IGradeService>().CalculateAsync(final.Id, default);
        var outcomes = Service<ILearningOutcomeService>();
        var current = (await outcomes.GetCourseOutcomesAsync(Fixture.CourseId, default))!.First();
        var request = new CompleteExamRequest
        {
            LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = current.Id, QuestionNumbers = [1, 2] }] }
        };
        await outcomes.CompleteExamAsync(final.Id, request, default);
    }

    public async Task<(Guid StudentOne, Guid StudentTwo, Guid StudentThree)> AddScoredExamAsync()
    {
        var students = await AddMatchedStudentsAsync();
        await Service<IAnswerKeyService>().UpdateAsync(Fixture.ExamId, ScoringFixture.KeyRequest(100, 2, ("A", "AB")), default);
        await Service<IGradeService>().CalculateAsync(Fixture.ExamId, default);
        return students;
    }

    public async Task<(Guid StudentOne, Guid StudentTwo, Guid StudentThree)> AddUnmatchedStudentsAsync()
    {
        var import = await Context.ExamImports.SingleAsync(item => item.ExamId == Fixture.ExamId);
        var one = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = ClassNumberOne, FirstName = "Ali", LastName = "Kaya", SourceFileName = "sinif.xlsx", RowNumber = 2 };
        var two = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = ClassNumberTwo, FirstName = "Ayşe", LastName = "Demir", SourceFileName = "sinif.xlsx", RowNumber = 3 };
        var three = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = ClassNumberThree, FirstName = "Can", LastName = "Işık", SourceFileName = "sinif.xlsx", RowNumber = 4 };
        var exactRecord = new OpticalExamRecord { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = ClassNumberOne, StudentName = "ALI KAYA", BookletType = "A", Answers = "AB", IsValid = true, LineNumber = 1 };
        var similarRecord = new OpticalExamRecord { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = "200000002", StudentName = "AYŞE DEMİR", BookletType = "A", Answers = "AB", IsValid = true, LineNumber = 2 };
        var strayRecord = new OpticalExamRecord { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = "900000009", StudentName = "BİLİNMEYEN KİŞİ", BookletType = "A", Answers = "AB", IsValid = true, LineNumber = 3 };
        Context.AddRange(one, two, three, exactRecord, similarRecord, strayRecord);
        await Context.SaveChangesAsync();
        StrayRecordId = strayRecord.Id;
        SimilarRecordId = similarRecord.Id;
        return (one.Id, two.Id, three.Id);
    }

    public async Task AddOpticalBookletRecordAsync(string bookletCode)
    {
        var import = await Context.ExamImports.SingleAsync(item => item.ExamId == Fixture.ExamId);
        Context.OpticalExamRecords.Add(new OpticalExamRecord { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = "88" + bookletCode, StudentName = "KİTAPÇIK", BookletType = bookletCode, Answers = "AB", IsValid = true, LineNumber = 90 + bookletCode[0] });
        await Context.SaveChangesAsync();
    }

    public Guid StrayRecordId { get; private set; }
    public Guid SimilarRecordId { get; private set; }

    public async Task<Guid> AddOpenEndedExamAsync(bool withStudents)
    {
        var versionId = await Context.Exams.Where(item => item.Id == Fixture.ExamId).Select(item => item.OpticalTemplateVersionId).SingleAsync();
        var exam = new Exam { Id = Guid.NewGuid(), OpticalTemplateVersionId = versionId, CourseId = Fixture.CourseId, ExamType = ExamType.Final, EvaluationType = EvaluationType.OpenEnded, CreatedAt = DateTime.UtcNow };
        var import = new ExamImport { Id = Guid.NewGuid(), ExamId = exam.Id, OpticalFileName = string.Empty, ClassListFileName = "sinif.xlsx", CreatedAt = DateTime.UtcNow };
        Context.AddRange(exam, import);
        if (withStudents) Context.ImportedStudents.Add(new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = ClassNumberOne, FirstName = "Ali", LastName = "Kaya", SourceFileName = "sinif.xlsx", RowNumber = 2 });
        await Context.SaveChangesAsync();
        return exam.Id;
    }

    public static IFormFile TextFile(string name, string content)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(content);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", name);
    }

    public static IFormFile Workbook(string name, params string[][] rows)
    {
        var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.AddWorksheet("Sayfa");
            for (var row = 0; row < rows.Length; row++)
            {
                for (var column = 0; column < rows[row].Length; column++) sheet.Cell(row + 1, column + 1).Value = rows[row][column];
            }
            workbook.SaveAs(stream);
        }
        stream.Position = 0;
        return new FormFile(stream, 0, stream.Length, "file", name);
    }

    public async Task<Guid> AddUserWithPasswordAsync(string password)
    {
        var created = await Fixture.AddUserAsync("sifreli", Fixture.OwnDepartmentId);
        created.PasswordHash = new PasswordHasher<User>().HashPassword(created, password);
        await Context.SaveChangesAsync();
        return created.Id;
    }

    public async ValueTask DisposeAsync()
    {
        await provider.DisposeAsync();
        await Fixture.DisposeAsync();
    }
}
