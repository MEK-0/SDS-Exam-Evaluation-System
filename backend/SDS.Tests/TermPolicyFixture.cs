// Not kuralı ve dönem raporu testleri için tek dersli, Dekan yetkili kullanıcılı SQLite in-memory düzenek kurar.
using System;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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

    private TermPolicyFixture(SqliteConnection connection, SdsDbContext context, FixedUser dean, Guid facultyId, Guid courseId, Guid termId, Guid templateVersionId)
    {
        this.connection = connection;
        this.dean = dean;
        this.templateVersionId = templateVersionId;
        Context = context;
        FacultyId = facultyId;
        CourseId = courseId;
        TermId = termId;
    }

    public SdsDbContext Context { get; }
    public Guid FacultyId { get; }
    public Guid CourseId { get; }
    public Guid TermId { get; }
    public AdminService Admin => new(Context, dean, new AccessPolicy(Context, dean), new AuditLog(Context, dean));
    public OrganizationService Organization => new(Context, dean, new AccessPolicy(Context, dean), new AuditLog(Context, dean));
    public TermAnalysisService TermReport => new(Context, new AccessPolicy(Context, dean));
    public GradingPolicyReader Reader => new(Context);

    public static async Task<TermPolicyFixture> CreateAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var context = new SdsDbContext(new DbContextOptionsBuilder<SdsDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var user = new User { Id = Guid.NewGuid(), Username = "dekan-" + Guid.NewGuid(), DisplayName = "Dekan", CreatedAt = DateTime.UtcNow };
        var year = new AcademicYear { Id = Guid.NewGuid(), Name = "2026-2027", IsActive = true };
        var (department, term) = TestInstitution.Add(context, year);
        var course = new Course { Id = Guid.NewGuid(), Code = "ARS101", Name = "Ders", AcademicYearId = year.Id, DepartmentId = department.Id, TermId = term.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        var versionId = TestOpticalTemplates.AddVersion(context);
        context.AddRange(user, year, course);
        TestInstitution.AddDean(context, user, department);
        await context.SaveChangesAsync();
        return new TermPolicyFixture(connection, context, new FixedUser(user.Id, UserRole.AdminInstructor), department.FacultyId, course.Id, term.Id, versionId);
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

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        await connection.DisposeAsync();
    }
}
