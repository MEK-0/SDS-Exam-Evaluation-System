// Fakülte, bölüm ve dönem modelinin varsayılan kayıtlarını ve ders yanıtını doğrular.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Courses;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class InstitutionTests
{
    [Fact]
    public async Task Y6_17_SeedIsIdempotent()
    {
        await using var setup = await InstitutionSetup.CreateAsync();
        var year = new AcademicYear { Id = Guid.NewGuid(), Name = "2026-2027", IsActive = true };
        setup.Context.AcademicYears.Add(year);
        await setup.Context.SaveChangesAsync();

        for (var round = 0; round < 3; round++)
        {
            await InstitutionDefaults.EnsureDefaultDepartmentAsync(setup.Context, default);
            await InstitutionDefaults.EnsureFallTermAsync(setup.Context, year.Id, default);
        }

        Assert.Equal(1, await setup.Context.Faculties.CountAsync(item => item.Name == InstitutionDefaults.FacultyName));
        Assert.Equal(1, await setup.Context.Departments.CountAsync());
        Assert.Equal(1, await setup.Context.Terms.CountAsync());
    }

    [Fact]
    public async Task Y1_1_CourseResponseCarriesDepartmentAndTerm()
    {
        await using var setup = await InstitutionSetup.CreateAsync();
        var year = new AcademicYear { Id = Guid.NewGuid(), Name = "2026-2027", IsActive = true };
        setup.Context.AcademicYears.Add(year);
        await setup.Context.SaveChangesAsync();
        var dean = await setup.AddDepartmentHeadAsync();
        var service = new CourseService(setup.Context, dean, new AccessPolicy(setup.Context, dean), new AuditLog(setup.Context, dean));

        var created = await service.CreateCourseAsync(await setup.OpenRequestAsync(year.Id, "BM101", "Programlama"), default);
        var loaded = await service.GetCourseAsync(created.Id, default);

        Assert.NotNull(loaded);
        Assert.Equal(InstitutionDefaults.DepartmentName, loaded.Department);
        Assert.Equal("2026-2027 Güz", loaded.Term);
        Assert.Equal(TermSeason.Fall, loaded.TermSeason);
        Assert.Equal(created.DepartmentId, loaded.DepartmentId);
        Assert.Equal(created.TermId, loaded.TermId);
        Assert.Equal("2026-2027", loaded.AcademicYear);
        Assert.Equal("BM101", loaded.Code);
        var list = await service.GetCoursesAsync(default);
        Assert.Equal(InstitutionDefaults.DepartmentName, list.Single().Department);
    }

    [Fact]
    public async Task Y1_1_ChangingAcademicYearMovesCourseToThatYearsFallTerm()
    {
        await using var setup = await InstitutionSetup.CreateAsync();
        var first = new AcademicYear { Id = Guid.NewGuid(), Name = "2025-2026", IsActive = false };
        var second = new AcademicYear { Id = Guid.NewGuid(), Name = "2026-2027", IsActive = true };
        setup.Context.AcademicYears.AddRange(first, second);
        await setup.Context.SaveChangesAsync();
        var dean = await setup.AddDepartmentHeadAsync();
        var service = new CourseService(setup.Context, dean, new AccessPolicy(setup.Context, dean), new AuditLog(setup.Context, dean));
        var created = await service.CreateCourseAsync(await setup.OpenRequestAsync(first.Id, "BM102", "Ders"), default);

        var updated = await service.UpdateCourseAsync(created.Id, new UpdateCourseRequest { Code = "BM102", Name = "Ders", AcademicYearId = second.Id }, default);

        Assert.NotNull(updated);
        Assert.Equal("2026-2027 Güz", updated.Term);
        Assert.NotEqual(created.TermId, updated.TermId);
    }

    private sealed class FixedUser(Guid id, string role) : ICurrentUser
    {
        public CurrentUser Get() => new(id, role);
    }

    private sealed class InstitutionSetup(SqliteConnection connection, SdsDbContext context) : IAsyncDisposable
    {
        public SdsDbContext Context { get; } = context;

        public async Task<CreateCourseRequest> OpenRequestAsync(Guid academicYearId, string code, string name)
        {
            var department = await InstitutionDefaults.EnsureDefaultDepartmentAsync(Context, default);
            var term = await InstitutionDefaults.EnsureFallTermAsync(Context, academicYearId, default);
            return TestCatalog.OpenRequest(Context, department.Id, term.Id, code, name);
        }

        public async Task<ICurrentUser> AddDepartmentHeadAsync()
        {
            var department = await InstitutionDefaults.EnsureDefaultDepartmentAsync(Context, default);
            var user = new User { Id = Guid.NewGuid(), Username = "baskan@sds.local", DisplayName = "Bölüm Başkanı", PasswordHash = "x", CreatedAt = DateTime.UtcNow };
            Context.Users.Add(user);
            Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.DepartmentHead, DepartmentId = department.Id });
            await Context.SaveChangesAsync();
            return new FixedUser(user.Id, RoleNames.DepartmentHead);
        }

        public async Task<ICurrentUser> AddDeanAsync()
        {
            var department = await InstitutionDefaults.EnsureDefaultDepartmentAsync(Context, default);
            var user = new User { Id = Guid.NewGuid(), Username = "dekan@sds.local", DisplayName = "Dekan", PasswordHash = "x", CreatedAt = DateTime.UtcNow };
            Context.Users.Add(user);
            TestInstitution.AddDean(Context, user, department);
            await Context.SaveChangesAsync();
            return new FixedUser(user.Id, RoleNames.Dean);
        }

        public static async Task<InstitutionSetup> CreateAsync()
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var context = new SdsDbContext(new DbContextOptionsBuilder<SdsDbContext>().UseSqlite(connection).Options);
            await context.Database.EnsureCreatedAsync();
            return new InstitutionSetup(connection, context);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
