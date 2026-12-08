// Yalnız Development: Bilgisayar Mühendisliği kataloğunu, koordinatör hesaplarını ve dönem derslerini hazırlar.
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SDS.Application.Bologna;
using SDS.Application.Coordinators;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Services;

namespace SDS.Infrastructure.Seeding;

public sealed class BolognaDevelopmentSeeder(
    SdsDbContext dbContext,
    IConfiguration configuration,
    BolognaOptions bolognaOptions,
    CredentialOptions credentialOptions,
    ITemporaryPasswordFile passwordFile,
    IAuditLog auditLog)
{
    public async Task SeedAsync(Guid termId, Guid departmentHeadUserId, CancellationToken cancellationToken)
    {
        if (!credentialOptions.IsDevelopment) return;
        var department = await EnsureDepartmentAsync(cancellationToken);
        await EnsureHeadAsync(department.Id, departmentHeadUserId, cancellationToken);
        await ResetPinnedPasswordAsync(cancellationToken);
        var path = bolognaOptions.SnapshotPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        await ImportNewCoursesAsync(department.Id, path, cancellationToken);
        await ProvisionCoordinatorsAsync(department, cancellationToken);
        await OpenCoursesAsync(department, termId, cancellationToken);
    }

    private async Task<Department> EnsureDepartmentAsync(CancellationToken cancellationToken)
    {
        var faculty = await InstitutionDefaults.EnsureDefaultFacultyAsync(dbContext, cancellationToken);
        var name = bolognaOptions.DepartmentName.Trim();
        var department = await dbContext.Departments.SingleOrDefaultAsync(item => item.FacultyId == faculty.Id && item.Name == name, cancellationToken);
        if (department is not null) return department;
        department = new Department { Id = Guid.NewGuid(), FacultyId = faculty.Id, Name = name };
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync(cancellationToken);
        return department;
    }

    private async Task EnsureHeadAsync(Guid departmentId, Guid userId, CancellationToken cancellationToken)
    {
        var exists = await dbContext.RoleAssignments.AnyAsync(
            item => item.UserId == userId && item.Role == ManagementRole.DepartmentHead && item.DepartmentId == departmentId,
            cancellationToken);
        if (exists) return;
        dbContext.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = userId, Role = ManagementRole.DepartmentHead, DepartmentId = departmentId });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task ImportNewCoursesAsync(Guid departmentId, string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var catalog = await new BolognaJsonSource(stream, bolognaOptions.ProgramId).ReadAsync(cancellationToken);
        var existing = await dbContext.CatalogCourses
            .Where(item => item.DepartmentId == departmentId)
            .Select(item => item.Code)
            .ToListAsync(cancellationToken);
        var incoming = catalog.Courses.Where(item => !existing.Contains(item.Code)).ToList();
        if (incoming.Count == 0) return;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var users = new Dictionary<string, Guid>();
        var versions = 0;
        foreach (var data in incoming)
        {
            var now = DateTime.UtcNow;
            var course = new CatalogCourse { Id = Guid.NewGuid(), DepartmentId = departmentId, Code = data.Code, CreatedAt = now, UpdatedAt = now };
            dbContext.CatalogCourses.Add(course);
            BolognaImportService.Copy(data, course, catalog.ProgramId, users);
            if (data.Outcomes.Count == 0) continue;
            var drafts = data.Outcomes.Select((item, index) => new OutcomeDraft(item.Code, item.Description, index + 1)).ToList();
            await CatalogLinker.AddVersionAsync(dbContext, course.Id, drafts, LearningOutcomeSource.Snapshot, null, cancellationToken);
            versions++;
        }
        var summary = $"Source={LearningOutcomeSource.Snapshot}; New={incoming.Count}; Versions={versions}";
        await auditLog.WriteAsync(AuditActions.BolognaImportApplied, "Department", departmentId, null, summary, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task ProvisionCoordinatorsAsync(Department department, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var result = await CoordinatorProvisioner.ProvisionAsync(dbContext, auditLog, department.Id, department.FacultyId, null, ReadFixedCredential(), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await CoordinatorAccountService.WriteToFileAsync(passwordFile, result, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task OpenCoursesAsync(Department department, Guid termId, CancellationToken cancellationToken)
    {
        var term = await dbContext.Terms.SingleAsync(item => item.Id == termId, cancellationToken);
        if (term.Status != TermStatus.Open) return;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await CourseOpener.OpenTermAsync(dbContext, auditLog, department.Id, department.FacultyId, term, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task ResetPinnedPasswordAsync(CancellationToken cancellationToken)
    {
        var requested = bool.TryParse(configuration["Seed:ResetPasswords"], out var value) && value;
        var credential = ReadFixedCredential();
        if (!requested || credential is null) return;
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Username == credential.Username, cancellationToken);
        if (user is null) return;
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, credential.Password);
        user.MustChangePassword = false;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private FixedCredential? ReadFixedCredential()
    {
        var username = configuration["Seed:PinnedAccountUsername"]?.Trim().ToLowerInvariant();
        var password = configuration["Seed:PinnedAccountPassword"];
        return string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password) ? null : new FixedCredential(username, password);
    }
}
