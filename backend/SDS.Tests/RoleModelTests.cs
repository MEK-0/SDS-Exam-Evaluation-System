// Rol atamaları, ders personeli, JWT rol claim'leri, eski rol türetimi ve geliştirme seed'ini doğrular.
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SDS.Application.Admin;
using SDS.Application.Auth;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class RoleModelTests
{
    private const string Password = "Test-Parola-123!";

    [Fact]
    public async Task K27_JwtCarriesRoleClaimsFromAssignments()
    {
        await using var setup = await RoleSetup.CreateAsync();
        var dean = await setup.AddUserAsync("dean", dean: true);
        var head = await setup.AddUserAsync("head", head: true);
        var staff = await setup.AddUserAsync("staff", staffKind: CourseStaffKind.Responsible);
        var assistant = await setup.AddUserAsync("assistant", staffKind: CourseStaffKind.Assistant);
        var both = await setup.AddUserAsync("both", dean: true, staffKind: CourseStaffKind.Responsible);

        Assert.Equal([RoleNames.Dean], await setup.LoginRolesAsync(dean));
        Assert.Equal([RoleNames.DepartmentHead], await setup.LoginRolesAsync(head));
        Assert.Equal([RoleNames.Instructor], await setup.LoginRolesAsync(staff));
        Assert.Equal([RoleNames.Instructor], await setup.LoginRolesAsync(assistant));
        Assert.Equal([RoleNames.Dean, RoleNames.Instructor], await setup.LoginRolesAsync(both));
    }

    [Fact]
    public async Task K27_LegacyRoleDerivedFromRoles()
    {
        await using var setup = await RoleSetup.CreateAsync();
        var cases = new (string Name, bool Dean, bool Head, CourseStaffKind? Kind, string Expected)[]
        {
            ("dean-only", true, false, null, RoleNames.Admin),
            ("head-only", false, true, null, RoleNames.Admin),
            ("dean-staff", true, false, CourseStaffKind.Responsible, RoleNames.AdminInstructor),
            ("head-staff", false, true, CourseStaffKind.Responsible, RoleNames.AdminInstructor),
            ("staff-only", false, false, CourseStaffKind.Responsible, RoleNames.Instructor),
            ("none", false, false, null, RoleNames.Instructor)
        };

        foreach (var item in cases)
        {
            var user = await setup.AddUserAsync(item.Name, item.Dean, item.Head, item.Kind);
            var login = await setup.LoginAsync(user);
            Assert.Equal(item.Expected, login.User.Role);
            var current = await setup.Auth.GetCurrentUserAsync(user.Id, default);
            Assert.Equal(item.Expected, current!.Role);
        }
    }

    [Fact]
    public void K27_CurrentUserHelpersFollowRolesAndLegacyRole()
    {
        var dean = new CurrentUser(Guid.NewGuid(), null, [RoleNames.Dean]);
        var head = new CurrentUser(Guid.NewGuid(), null, [RoleNames.DepartmentHead, RoleNames.Instructor]);
        var staff = new CurrentUser(Guid.NewGuid(), RoleNames.Instructor);
        var legacyAdminInstructor = new CurrentUser(Guid.NewGuid(), RoleNames.AdminInstructor);
        var none = new CurrentUser(Guid.NewGuid(), null, []);

        Assert.True(dean.IsDean);
        Assert.False(dean.IsDepartmentHead);
        Assert.False(dean.IsStaffAnywhere);
        Assert.True(dean.IsAdministrator);
        Assert.True(head.IsDepartmentHead);
        Assert.True(head.IsStaffAnywhere);
        Assert.True(head.IsAdministrator);
        Assert.True(staff.IsStaffAnywhere);
        Assert.False(staff.IsAdministrator);
        Assert.True(legacyAdminInstructor.IsDean);
        Assert.True(legacyAdminInstructor.IsStaffAnywhere);
        Assert.False(none.IsAdministrator);
        Assert.False(none.IsStaffAnywhere);
        Assert.Equal("Dean,DepartmentHead", RoleNames.Management);
    }

    [Fact]
    public async Task K33_UserWithoutAssignmentsHasNoRoles()
    {
        await using var setup = await RoleSetup.CreateAsync();
        var user = await setup.AddUserAsync("rolsuz");

        var login = await setup.LoginAsync(user);

        Assert.Empty(login.User.Roles);
        Assert.Empty(setup.ReadRoleClaims(login.AccessToken));
        var current = await setup.Auth.GetCurrentUserAsync(user.Id, default);
        Assert.NotNull(current);
        Assert.Empty(current.Roles);
    }

    [Fact]
    public async Task K33_ManagedUserCreationMapsLegacyRoleToAssignments()
    {
        await using var setup = await RoleSetup.CreateAsync();
        var actor = await setup.AddUserAsync("actor", dean: true);
        var admin = setup.Admin(actor.Id);

        var deanOnly = await admin.CreateUserAsync(NewUser("dekan@sds.local", UserRole.Admin), default);
        var instructor = await admin.CreateUserAsync(NewUser("ogretmen@sds.local", UserRole.Instructor), default);

        Assert.Equal(RoleNames.Admin, deanOnly.User.Role);
        Assert.Equal(RoleNames.Instructor, instructor.User.Role);
        var deanUser = await setup.Context.Users.SingleAsync(item => item.Id == deanOnly.User.Id);
        var instructorUser = await setup.Context.Users.SingleAsync(item => item.Id == instructor.User.Id);
        Assert.Null(deanUser.DepartmentId);
        Assert.NotNull(instructorUser.DepartmentId);
        Assert.Single(await setup.Context.RoleAssignments.Where(item => item.UserId == deanUser.Id && item.Role == ManagementRole.Dean).ToListAsync());
        Assert.Empty(await setup.Context.RoleAssignments.Where(item => item.UserId == instructorUser.Id).ToListAsync());
    }

    [Fact]
    public async Task K33_DemotingManagedUserRemovesAssignmentsAndKeepsLastDean()
    {
        await using var setup = await RoleSetup.CreateAsync();
        var actor = await setup.AddUserAsync("actor", dean: true);
        var other = await setup.AddUserAsync("other", dean: true);
        var admin = setup.Admin(actor.Id);

        var demotion = UpdateUser(other, UserRole.Instructor);
        demotion.RevokedAssignmentIds = await setup.Context.RoleAssignments.Where(item => item.UserId == other.Id).Select(item => item.Id).ToListAsync();
        demotion.Reason = "Görev değişikliği";
        var updated = await admin.UpdateUserAsync(other.Id, demotion, default);

        Assert.Equal(RoleNames.Instructor, updated!.Role);
        Assert.Empty(await setup.Context.RoleAssignments.Where(item => item.UserId == other.Id).ToListAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => admin.UpdateUserAsync(actor.Id, UpdateUser(actor, UserRole.Instructor), default));
    }

    [Fact]
    public async Task K33_ManagedUserListDerivesLegacyRoleFromAssignmentsAndStaff()
    {
        await using var setup = await RoleSetup.CreateAsync();
        var actor = await setup.AddUserAsync("actor", dean: true);
        await setup.AddUserAsync("both", dean: true, staffKind: CourseStaffKind.Responsible);
        await setup.AddUserAsync("staff", staffKind: CourseStaffKind.Assistant);

        var users = await setup.Admin(actor.Id).GetUsersAsync(null, default);

        Assert.Equal(RoleNames.Admin, users.Single(item => item.Username == "actor").Role);
        Assert.Equal(RoleNames.AdminInstructor, users.Single(item => item.Username == "both").Role);
        Assert.Equal(RoleNames.Instructor, users.Single(item => item.Username == "staff").Role);
    }

    [Fact]
    public async Task K33_UserWithoutManagementAssignmentCannotUseAdminService()
    {
        await using var setup = await RoleSetup.CreateAsync();
        var staff = await setup.AddUserAsync("staff", staffKind: CourseStaffKind.Responsible);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => setup.Admin(staff.Id).GetUsersAsync(null, default));
    }

    [Fact]
    public async Task K33_DemoSeedIsIdempotentAndCreatesAllRoles()
    {
        await using var setup = await RoleSetup.CreateAsync();
        var seeder = new DevelopmentSeeder(setup.Context, SeedConfiguration(), new OpticalTemplateSeeder(setup.Context));

        await seeder.SeedDataAsync(default);
        var first = await Counts(setup.Context);
        await seeder.SeedDataAsync(default);
        var second = await Counts(setup.Context);

        Assert.Equal(first, second);
        var users = await setup.Context.Users.Include(item => item.RoleAssignments).Include(item => item.CourseStaffAssignments).ToListAsync();
        Assert.Contains(users, item => item.Username == "admin@sds.local" && item.DepartmentId is null && item.RoleAssignments.Any(role => role.Role == ManagementRole.Dean) && item.CourseStaffAssignments.Count == 0);
        Assert.Contains(users, item => item.Username == "admin.instructor@sds.local" && item.DepartmentId is not null && item.RoleAssignments.Count == 0 && item.CourseStaffAssignments.Any(staff => staff.Kind == CourseStaffKind.Responsible));
        Assert.Contains(users, item => item.Username == "sysadmin@sds.local" && item.DepartmentId is null && item.CourseStaffAssignments.Count == 0 && item.RoleAssignments.Single().Role == ManagementRole.SystemAdmin);
        Assert.Contains(users, item => item.Username == "department.head@sds.local" && item.DepartmentId is not null && item.RoleAssignments.Any(role => role.Role == ManagementRole.DepartmentHead));
        Assert.Contains(users, item => item.Username == "instructor@sds.local" && item.CourseStaffAssignments.Any(staff => staff.Kind == CourseStaffKind.Responsible));
        Assert.Contains(users, item => item.Username == "assistant@sds.local" && item.CourseStaffAssignments.Any(staff => staff.Kind == CourseStaffKind.Assistant));
        Assert.All(users, item => Assert.EndsWith("@sds.local", item.Username));
    }

    [Fact]
    public async Task ROL_ReseedRemovesLegacyDeanAssignmentFromAdminInstructor()
    {
        await using var setup = await RoleSetup.CreateAsync();
        var seeder = new DevelopmentSeeder(setup.Context, SeedConfiguration(), new OpticalTemplateSeeder(setup.Context));
        await seeder.SeedDataAsync(default);
        var user = await setup.Context.Users.SingleAsync(item => item.Username == "admin.instructor@sds.local");
        var faculty = await setup.Context.Faculties.SingleAsync();
        setup.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.Dean, FacultyId = faculty.Id });
        await setup.Context.SaveChangesAsync();

        await seeder.SeedDataAsync(default);

        Assert.False(await setup.Context.RoleAssignments.AnyAsync(item => item.UserId == user.Id));
        Assert.True(await setup.Context.CourseStaff.AnyAsync(item => item.UserId == user.Id && item.Kind == CourseStaffKind.Responsible));
    }

    private static async Task<int[]> Counts(SdsDbContext context)
    {
        return
        [
            await context.Users.CountAsync(),
            await context.RoleAssignments.CountAsync(),
            await context.CourseStaff.CountAsync(),
            await context.Faculties.CountAsync(),
            await context.Departments.CountAsync(),
            await context.Terms.CountAsync(),
            await context.Courses.CountAsync(),
            await context.Exams.CountAsync(),
            await context.AcademicYears.CountAsync()
        ];
    }

    private static IConfiguration SeedConfiguration()
    {
        return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Seed:AdminPassword"] = Password,
            ["Seed:AdminInstructorPassword"] = Password,
            ["Seed:InstructorPassword"] = Password
        }).Build();
    }

    private static CreateManagedUserRequest NewUser(string email, UserRole role)
    {
        return new CreateManagedUserRequest { FirstName = "Test", LastName = "Kullanıcı", Username = email, Role = role, IsActive = true };
    }

    private static UpdateManagedUserRequest UpdateUser(User user, UserRole role)
    {
        return new UpdateManagedUserRequest { FirstName = user.FirstName.Length == 0 ? "Test" : user.FirstName, LastName = user.LastName.Length == 0 ? "Kullanıcı" : user.LastName, Username = user.Username + "@sds.local", Role = role, IsActive = true };
    }

    private sealed class FixedUser(Guid id) : ICurrentUser
    {
        public CurrentUser Get() => new(id, RoleNames.Admin);
    }

    private sealed class RoleSetup : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        private readonly Department department;
        private readonly Course course;
        private readonly PasswordHasher<User> hasher = new();

        private RoleSetup(SqliteConnection connection, SdsDbContext context, Department department, Course course)
        {
            this.connection = connection;
            this.department = department;
            this.course = course;
            Context = context;
            Auth = new AuthService(context, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "local-development-key-with-more-than-32-chars",
                ["Jwt:Issuer"] = "SDS.Api",
                ["Jwt:Audience"] = "SDS.Frontend"
            }).Build());
        }

        public SdsDbContext Context { get; }
        public AuthService Auth { get; }

        public AdminService Admin(Guid actorId) => new(Context, new FixedUser(actorId), new AccessPolicy(Context, new FixedUser(actorId)), new AuditLog(Context, new FixedUser(actorId)));

        public static async Task<RoleSetup> CreateAsync()
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var context = new SdsDbContext(new DbContextOptionsBuilder<SdsDbContext>().UseSqlite(connection).Options);
            await context.Database.EnsureCreatedAsync();
            var department = await InstitutionDefaults.EnsureDefaultDepartmentAsync(context, default);
            var year = new AcademicYear { Id = Guid.NewGuid(), Name = "2026-2027", IsActive = true };
            context.AcademicYears.Add(year);
            await context.SaveChangesAsync();
            var term = await InstitutionDefaults.EnsureFallTermAsync(context, year.Id, default);
            var course = new Course { Id = Guid.NewGuid(), Code = "ROL101", Name = "Ders", AcademicYearId = year.Id, DepartmentId = department.Id, TermId = term.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow }.WithCatalog();
            context.Courses.Add(course);
            await context.SaveChangesAsync();
            return new RoleSetup(connection, context, department, course);
        }

        public async Task<User> AddUserAsync(string username, bool dean = false, bool head = false, CourseStaffKind? staffKind = null)
        {
            var user = new User { Id = Guid.NewGuid(), Username = username, DisplayName = username, CreatedAt = DateTime.UtcNow, DepartmentId = department.Id };
            user.PasswordHash = hasher.HashPassword(user, Password);
            Context.Users.Add(user);
            if (dean) Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.Dean, FacultyId = department.FacultyId });
            if (head) Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.DepartmentHead, DepartmentId = department.Id });
            if (staffKind.HasValue) Context.CourseStaff.Add(new CourseStaff { CourseId = course.Id, UserId = user.Id, Kind = staffKind.Value, CreatedAt = DateTime.UtcNow });
            await Context.SaveChangesAsync();
            return user;
        }

        public async Task<LoginResponse> LoginAsync(User user)
        {
            var login = await Auth.LoginAsync(new LoginRequest { Username = user.Username, Password = Password }, default);
            Assert.NotNull(login);
            return login;
        }

        public async Task<IReadOnlyList<string>> LoginRolesAsync(User user)
        {
            var login = await LoginAsync(user);
            var claims = ReadRoleClaims(login.AccessToken);
            Assert.Equal(claims, login.User.Roles);
            return claims;
        }

        public IReadOnlyList<string> ReadRoleClaims(string token)
        {
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
            return jwt.Claims.Where(claim => claim.Type is ClaimTypes.Role or "role").Select(claim => claim.Value).ToList();
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
