// Not kuralı ve dönem raporu testleri için tek dersli, Dekan yetkili kullanıcılı SQLite in-memory düzenek kurar.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SDS.Application.GradingPolicies;
using SDS.Application.LearningOutcomes;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Services;

namespace SDS.Tests;

internal sealed class FixedUser(Guid id, UserRole role) : ICurrentUser
{
    public CurrentUser Get() => new(id, role.ToString());
}

internal sealed class TermPolicyFixture : IAsyncDisposable
{
    private readonly SqliteConnection connection;
    private readonly Guid templateVersionId;
    private readonly FixedUser dean;

    private TermPolicyFixture(SqliteConnection connection, SdsDbContext context, FixedUser dean, FixedUser head, Guid facultyId, Guid departmentId, Guid courseId, Guid termId, Guid templateVersionId)
    {
        DepartmentId = departmentId;
        this.connection = connection;
        this.dean = dean;
        Head = head;
        this.templateVersionId = templateVersionId;
        Context = context;
        FacultyId = facultyId;
        CourseId = courseId;
        TermId = termId;
    }

    public SdsDbContext Context { get; }
    public FixedUser Head { get; }
    public Guid FacultyId { get; }
    public Guid DepartmentId { get; }
    public Guid UserId => dean.Get().Id!.Value;
    public Guid CourseId { get; }
    public Guid TermId { get; }
    public AdminService Admin => new(Context, dean, new AccessPolicy(Context, dean), new AuditLog(Context, dean));
    public OrganizationService Organization => new(Context, dean, new AccessPolicy(Context, dean), new AuditLog(Context, dean));
    public TermAnalysisService TermReport => new(Context, new AccessPolicy(Context, dean));
    public TermAnalysisService TermReportWith(IGradingPolicyReader reader) => new(Context, new AccessPolicy(Context, dean), reader);
    public GradingPolicyReader Reader => new(Context);
    public GradeService Grades => new(Context, dean, new AccessPolicy(Context, dean), new AuditLog(Context, dean));
    public AnalysisService Analysis => new(Context, new AccessPolicy(Context, dean));
    public LearningOutcomeService Outcomes => new(Context, new AccessPolicy(Context, dean), new AuditLog(Context, dean));
    public AnswerKeyService AnswerKeys => new(Context, new AccessPolicy(Context, dean), new AuditLog(Context, dean), dean);

    public static async Task<TermPolicyFixture> CreateAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var context = new SdsDbContext(new DbContextOptionsBuilder<SdsDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var user = new User { Id = Guid.NewGuid(), Username = "dekan-" + Guid.NewGuid(), DisplayName = "Dekan", CreatedAt = DateTime.UtcNow };
        var year = new AcademicYear { Id = Guid.NewGuid(), Name = "2026-2027", IsActive = true };
        var (department, term) = TestInstitution.Add(context, year);
        var course = new Course { Id = Guid.NewGuid(), Code = "ARS101", Name = "Ders", AcademicYearId = year.Id, DepartmentId = department.Id, TermId = term.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow }.WithCatalog();
        var versionId = TestOpticalTemplates.AddVersion(context);
        context.AddRange(user, year, course);
        context.CourseStaff.Add(new CourseStaff { CourseId = course.Id, UserId = user.Id, Kind = CourseStaffKind.Responsible, CreatedAt = DateTime.UtcNow });
        TestInstitution.AddDean(context, user, department);
        var headUser = new User { Id = Guid.NewGuid(), Username = "baskan-" + Guid.NewGuid(), DisplayName = "Bölüm Başkanı", CreatedAt = DateTime.UtcNow };
        context.Add(headUser);
        context.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = headUser.Id, Role = ManagementRole.DepartmentHead, DepartmentId = department.Id });
        await context.SaveChangesAsync();
        return new TermPolicyFixture(connection, context, new FixedUser(user.Id, UserRole.AdminInstructor), new FixedUser(headUser.Id, UserRole.Admin), department.FacultyId, department.Id, course.Id, term.Id, versionId);
    }

    public async Task<Term> AddTermAsync(string yearName, TermSeason season, TermStatus status = TermStatus.Open)
    {
        var year = await Context.AcademicYears.SingleOrDefaultAsync(item => item.Name == yearName);
        if (year is null)
        {
            year = new AcademicYear { Id = Guid.NewGuid(), Name = yearName };
            Context.AcademicYears.Add(year);
        }
        var term = new Term { Id = Guid.NewGuid(), AcademicYearId = year.Id, Season = season, Status = status };
        Context.Terms.Add(term);
        await Context.SaveChangesAsync();
        return term;
    }

    public async Task SetTermStatusAsync(Guid termId, TermStatus status)
    {
        var term = await Context.Terms.SingleAsync(item => item.Id == termId);
        term.Status = status;
        await Context.SaveChangesAsync();
    }

    public async Task AddCompletedExamAsync(ExamType type, decimal score, string studentNumber = "111111111")
    {
        var exam = new Exam { Id = Guid.NewGuid(), CourseId = CourseId, OpticalTemplateVersionId = templateVersionId, ExamType = type, EvaluationType = EvaluationType.MultipleChoice, Status = ExamStatus.Completed, CreatedAt = DateTime.UtcNow.AddMinutes((int)type) };
        var import = new ExamImport { Id = Guid.NewGuid(), ExamId = exam.Id, OpticalFileName = "optik.txt", ClassListFileName = "sinif.xlsx", CreatedAt = DateTime.UtcNow };
        var student = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = studentNumber, FirstName = "Öğrenci", LastName = "Bir", SourceFileName = "sinif.xlsx", RowNumber = 2 };
        import.ImportedStudents = [student];
        Context.AddRange(exam, import);
        Context.ExamResults.Add(new ExamResult { Id = Guid.NewGuid(), ExamId = exam.Id, ImportedStudentId = student.Id, RawScore = score, ScaledScore = score, AdjustedScore = score, Status = GradeStatus.Graded, CalculatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await Context.SaveChangesAsync();
    }

    public async Task<Guid> AddCourseAsync(Guid termId, string code)
    {
        var term = await Context.Terms.AsNoTracking().SingleAsync(item => item.Id == termId);
        var course = new Course { Id = Guid.NewGuid(), Code = code, Name = "Ders " + code, AcademicYearId = term.AcademicYearId, DepartmentId = DepartmentId, TermId = termId, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow }.WithCatalog();
        Context.Courses.Add(course);
        Context.CourseStaff.Add(new CourseStaff { CourseId = course.Id, UserId = UserId, Kind = CourseStaffKind.Responsible, CreatedAt = DateTime.UtcNow });
        await Context.SaveChangesAsync();
        return course.Id;
    }

    public FixedUser Dean => dean;

    public async Task<Guid> AddOpenEndedExamAsync()
    {
        var exam = new Exam { Id = Guid.NewGuid(), CourseId = CourseId, OpticalTemplateVersionId = templateVersionId, ExamType = ExamType.Midterm, EvaluationType = EvaluationType.OpenEnded, Status = ExamStatus.Draft, CreatedAt = DateTime.UtcNow };
        var import = new ExamImport { Id = Guid.NewGuid(), ExamId = exam.Id, OpticalFileName = string.Empty, ClassListFileName = "sinif.xlsx", CreatedAt = DateTime.UtcNow };
        import.ImportedStudents = [new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = "300000001", FirstName = "Öğrenci", LastName = "Açık", SourceFileName = "sinif.xlsx", RowNumber = 2 }];
        Context.AddRange(exam, import);
        await Context.SaveChangesAsync();
        return exam.Id;
    }

    public Task<Guid> CompleteExamAsync(Guid courseId, ExamType type, params (string Number, decimal Score)[] students)
    {
        return CompleteExamWithOutcomeAsync(courseId, type, null, students);
    }

    public async Task<Guid> CompleteExamWithOutcomeAsync(Guid courseId, ExamType type, Guid? existingOutcomeId, params (string Number, decimal Score)[] students)
    {
        var exam = new Exam { Id = Guid.NewGuid(), CourseId = courseId, OpticalTemplateVersionId = templateVersionId, ExamType = type, EvaluationType = EvaluationType.MultipleChoice, Status = ExamStatus.Draft, MatchingConfirmed = true, CreatedAt = DateTime.UtcNow.AddMinutes((int)type) };
        var import = new ExamImport { Id = Guid.NewGuid(), ExamId = exam.Id, OpticalFileName = "optik.txt", ClassListFileName = "sinif.xlsx", CreatedAt = DateTime.UtcNow };
        var key = new ExamAnswerKey { Id = Guid.NewGuid(), ExamId = exam.Id, MaximumScore = 100, QuestionCount = 2, Status = AnswerKeyStatus.Validated, UpdatedAt = DateTime.UtcNow };
        key.Questions = [new ExamQuestion { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, CanonicalQuestionNumber = 1, Points = 50 }, new ExamQuestion { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, CanonicalQuestionNumber = 2, Points = 50 }];
        var booklet = new ExamBooklet { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, BookletCode = "A", QuestionCount = 2 };
        booklet.Questions = key.Questions.Select(question => new BookletQuestion { Id = Guid.NewGuid(), ExamBookletId = booklet.Id, ExamQuestionId = question.Id, DisplayQuestionNumber = question.CanonicalQuestionNumber, AcceptedAnswers = "A" }).ToList();
        key.Booklets = [booklet];
        var imported = new List<ImportedStudent>();
        var row = 1;
        foreach (var (number, score) in students)
        {
            var student = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = number, FirstName = "Öğrenci", LastName = number, SourceFileName = "sinif.xlsx", RowNumber = ++row };
            imported.Add(student);
            Context.ExamResults.Add(new ExamResult { Id = Guid.NewGuid(), ExamId = exam.Id, ImportedStudentId = student.Id, RawScore = score, ScaledScore = score, AdjustedScore = score, Status = GradeStatus.Graded, CalculatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        }
        import.ImportedStudents = imported;
        Context.AddRange(exam, import, key);
        Context.ExamAnswerKeyVersions.Add(new ExamAnswerKeyVersion { Id = Guid.NewGuid(), ExamId = exam.Id, VersionNo = 1, Status = AnswerKeyStatus.Validated, MaximumScore = 100, QuestionCount = 2, CreatedAt = DateTime.UtcNow });
        await Context.SaveChangesAsync();
        var outcomeId = existingOutcomeId ?? (await Outcomes.CreateOutcomeAsync(courseId, new CreateLearningOutcomeRequest { Description = "Çıktı " + exam.Id }, default))!.Id;
        var request = new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcomeId, QuestionNumbers = [1, 2] }] } };
        await Outcomes.CompleteExamAsync(exam.Id, request, default);
        return exam.Id;
    }

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        await connection.DisposeAsync();
    }
}
