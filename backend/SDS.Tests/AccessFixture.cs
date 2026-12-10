// Erişim matrisi testleri için iki fakülteli, rol başına kullanıcılı SQLite in-memory düzenek kurar.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;

namespace SDS.Tests;

public enum AccessRole
{
    Responsible,
    Assistant,
    NonStaffInstructor,
    OwnDepartmentHead,
    OtherDepartmentHead,
    DeanWithoutStaff,
    DeanWhoIsStaff,
    ForeignDean,
    NoRole,
    SystemAdmin
}

internal sealed class StaleClaimUser(Guid id, IReadOnlyCollection<string> claims) : ICurrentUser
{
    public CurrentUser Get() => new(id, null, claims);
}

internal sealed class AccessFixture : IAsyncDisposable
{
    private readonly SqliteConnection connection;
    private readonly Dictionary<AccessRole, StaleClaimUser> users = new();

    private AccessFixture(SqliteConnection connection, SdsDbContext context)
    {
        this.connection = connection;
        Context = context;
    }

    public SdsDbContext Context { get; }
    public Guid OwnFacultyId { get; private set; }
    public Guid ForeignFacultyId { get; private set; }
    public Guid OwnDepartmentId { get; private set; }
    public Guid OtherDepartmentId { get; private set; }
    public Guid ForeignDepartmentId { get; private set; }
    public Guid CourseId { get; private set; }
    public Guid OtherCourseId { get; private set; }
    public Guid ExamId { get; private set; }
    public Guid TemplateId { get; private set; }
    public Guid AcademicYearId { get; private set; }
    public Guid TermId { get; private set; }
    public Guid NewcomerId { get; private set; }
    public Guid SecondNewcomerId { get; private set; }
    public Guid HeadBDepartmentId { get; private set; }
    public Guid HeadBId { get; private set; }
    public Guid SecondOwnHeadId { get; private set; }

    public Guid UserId(AccessRole role) => users[role].Get().Id!.Value;

    public ICurrentUser User(AccessRole role) => users[role];

    public IAccessPolicy Policy(AccessRole role) => new AccessPolicy(Context, users[role]);

    public static async Task<AccessFixture> CreateAsync(params IInterceptor[] interceptors)
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var context = new SdsDbContext(new DbContextOptionsBuilder<SdsDbContext>().UseSqlite(connection).AddInterceptors(interceptors).Options);
        await context.Database.EnsureCreatedAsync();
        var fixture = new AccessFixture(connection, context);
        await fixture.SeedAsync();
        return fixture;
    }

    public async Task SubmitReportAsync()
    {
        Context.CourseReportSubmissions.Add(new CourseReportSubmission { Id = Guid.NewGuid(), CourseId = CourseId, Status = ReportSubmissionStatus.Submitted, SubmittedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await Context.SaveChangesAsync();
    }

    public async Task<User> AddUserAsync(string name, Guid? departmentId)
    {
        var user = new User { Id = Guid.NewGuid(), Username = name + "@sds.local", DisplayName = name, PasswordHash = "x", DepartmentId = departmentId, CreatedAt = DateTime.UtcNow };
        Context.Users.Add(user);
        await Context.SaveChangesAsync();
        return user;
    }

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        await connection.DisposeAsync();
    }

    private async Task SeedAsync()
    {
        var own = await InstitutionDefaults.EnsureDefaultDepartmentAsync(Context, default);
        var other = new Department { Id = Guid.NewGuid(), FacultyId = own.FacultyId, Name = "Başka Bölüm" };
        var foreignFaculty = new Faculty { Id = Guid.NewGuid(), Name = "Başka Fakülte" };
        var foreign = new Department { Id = Guid.NewGuid(), FacultyId = foreignFaculty.Id, Name = "Yabancı Bölüm" };
        var year = new AcademicYear { Id = Guid.NewGuid(), Name = "2026-2027", IsActive = true };
        Context.AddRange(other, foreignFaculty, foreign, year);
        await Context.SaveChangesAsync();
        var term = await InstitutionDefaults.EnsureFallTermAsync(Context, year.Id, default);
        OwnFacultyId = own.FacultyId;
        ForeignFacultyId = foreignFaculty.Id;
        OwnDepartmentId = own.Id;
        OtherDepartmentId = other.Id;
        ForeignDepartmentId = foreign.Id;
        AcademicYearId = year.Id;
        TermId = term.Id;
        var course = NewCourse("ERS101", own.Id, year.Id, term.Id);
        var otherCourse = NewCourse("ERS201", other.Id, year.Id, term.Id);
        var versionId = TestOpticalTemplates.AddVersion(Context);
        var exam = new Exam { Id = Guid.NewGuid(), OpticalTemplateVersionId = versionId, CourseId = course.Id, ExamType = ExamType.Midterm, EvaluationType = EvaluationType.MultipleChoice, CreatedAt = DateTime.UtcNow };
        var import = new ExamImport { Id = Guid.NewGuid(), ExamId = exam.Id, OpticalFileName = "optik.txt", ClassListFileName = "sinif.xlsx", CreatedAt = DateTime.UtcNow };
        Context.AddRange(course, otherCourse, exam, import);
        await Context.SaveChangesAsync();
        CourseId = course.Id;
        OtherCourseId = otherCourse.Id;
        ExamId = exam.Id;
        TemplateId = await Context.OpticalTemplateVersions.Where(item => item.Id == versionId).Select(item => item.OpticalTemplateId).SingleAsync();
        await SeedUsersAsync(own, other, foreign);
    }

    private async Task SeedUsersAsync(Department own, Department other, Department foreign)
    {
        var responsible = await AddRoleUserAsync(AccessRole.Responsible, own.Id, [RoleNames.Instructor]);
        var assistant = await AddRoleUserAsync(AccessRole.Assistant, own.Id, [RoleNames.Instructor]);
        var nonStaff = await AddRoleUserAsync(AccessRole.NonStaffInstructor, other.Id, [RoleNames.Instructor]);
        var ownHead = await AddRoleUserAsync(AccessRole.OwnDepartmentHead, own.Id, [RoleNames.DepartmentHead]);
        var otherHead = await AddRoleUserAsync(AccessRole.OtherDepartmentHead, other.Id, [RoleNames.DepartmentHead]);
        var dean = await AddRoleUserAsync(AccessRole.DeanWithoutStaff, null, [RoleNames.Dean]);
        var deanStaff = await AddRoleUserAsync(AccessRole.DeanWhoIsStaff, own.Id, [RoleNames.Dean, RoleNames.Instructor]);
        var foreignDean = await AddRoleUserAsync(AccessRole.ForeignDean, null, [RoleNames.Dean]);
        await AddRoleUserAsync(AccessRole.NoRole, null, []);
        var systemAdmin = await AddRoleUserAsync(AccessRole.SystemAdmin, null, [RoleNames.SystemAdmin]);
        Context.CourseStaff.AddRange(
            new CourseStaff { CourseId = CourseId, UserId = responsible.Id, Kind = CourseStaffKind.Responsible, CreatedAt = DateTime.UtcNow },
            new CourseStaff { CourseId = CourseId, UserId = assistant.Id, Kind = CourseStaffKind.Assistant, CreatedAt = DateTime.UtcNow },
            new CourseStaff { CourseId = CourseId, UserId = deanStaff.Id, Kind = CourseStaffKind.Responsible, CreatedAt = DateTime.UtcNow },
            new CourseStaff { CourseId = OtherCourseId, UserId = nonStaff.Id, Kind = CourseStaffKind.Responsible, CreatedAt = DateTime.UtcNow });
        Context.RoleAssignments.AddRange(
            new RoleAssignment { Id = Guid.NewGuid(), UserId = ownHead.Id, Role = ManagementRole.DepartmentHead, DepartmentId = own.Id },
            new RoleAssignment { Id = Guid.NewGuid(), UserId = otherHead.Id, Role = ManagementRole.DepartmentHead, DepartmentId = other.Id },
            new RoleAssignment { Id = Guid.NewGuid(), UserId = dean.Id, Role = ManagementRole.Dean, FacultyId = own.FacultyId },
            new RoleAssignment { Id = Guid.NewGuid(), UserId = deanStaff.Id, Role = ManagementRole.Dean, FacultyId = own.FacultyId },
            new RoleAssignment { Id = Guid.NewGuid(), UserId = foreignDean.Id, Role = ManagementRole.Dean, FacultyId = foreign.FacultyId },
            new RoleAssignment { Id = Guid.NewGuid(), UserId = systemAdmin.Id, Role = ManagementRole.SystemAdmin });
        NewcomerId = (await AddUserAsync("yeni1", own.Id)).Id;
        SecondNewcomerId = (await AddUserAsync("yeni2", own.Id)).Id;
        Context.CourseStaff.Add(new CourseStaff { CourseId = CourseId, UserId = NewcomerId, Kind = CourseStaffKind.Assistant, CreatedAt = DateTime.UtcNow });
        var departmentB = new Department { Id = Guid.NewGuid(), FacultyId = own.FacultyId, Name = "B Bölümü" };
        Context.Departments.Add(departmentB);
        await Context.SaveChangesAsync();
        HeadBDepartmentId = departmentB.Id;
        HeadBId = (await AddUserAsync("basb", own.Id)).Id;
        SecondOwnHeadId = (await AddUserAsync("basikinci", own.Id)).Id;
        Context.RoleAssignments.AddRange(
            new RoleAssignment { Id = Guid.NewGuid(), UserId = HeadBId, Role = ManagementRole.DepartmentHead, DepartmentId = departmentB.Id },
            new RoleAssignment { Id = Guid.NewGuid(), UserId = SecondOwnHeadId, Role = ManagementRole.DepartmentHead, DepartmentId = own.Id });
        await Context.SaveChangesAsync();
    }

    private async Task<User> AddRoleUserAsync(AccessRole role, Guid? departmentId, string[] claims)
    {
        var user = await AddUserAsync(role.ToString().ToLowerInvariant(), departmentId);
        users[role] = new StaleClaimUser(user.Id, claims);
        return user;
    }

    private static Course NewCourse(string code, Guid departmentId, Guid yearId, Guid termId)
    {
        return new Course { Id = Guid.NewGuid(), Code = code, Name = "Ders " + code, AcademicYearId = yearId, DepartmentId = departmentId, TermId = termId, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow }.WithCatalog();
    }
}
