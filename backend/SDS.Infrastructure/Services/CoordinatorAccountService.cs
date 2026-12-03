// Sistemde hesabı olmayan koordinatörleri listeler ve yetkili onayıyla hesaplarını açar.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Coordinators;
using SDS.Application.Security;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

public sealed class CoordinatorAccountService(
    SdsDbContext dbContext,
    IAccessPolicy accessPolicy,
    IAuditLog auditLog,
    ITemporaryPasswordFile passwordFile,
    CredentialOptions credentialOptions) : ICoordinatorAccountService
{
    public async Task<IReadOnlyCollection<MissingCoordinatorResponse>> GetMissingAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        await EnsureAccessAsync(departmentId, cancellationToken);
        var courses = await CoordinatorProvisioner.LoadCoursesAsync(dbContext, departmentId, cancellationToken);
        var roster = CoordinatorProvisioner.Roster(courses);
        var usernames = roster.Select(item => item.Username).ToList();
        var existing = await dbContext.Users.AsNoTracking()
            .Where(item => usernames.Contains(item.Username))
            .Select(item => item.Username)
            .ToListAsync(cancellationToken);
        return roster.Where(item => !existing.Contains(item.Username)).ToList();
    }

    public async Task<CreateCoordinatorAccountsResponse> CreateAccountsAsync(
        Guid departmentId,
        CreateCoordinatorAccountsRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureAccessAsync(departmentId, cancellationToken);
        var facultyId = await dbContext.Departments
            .Where(item => item.Id == departmentId)
            .Select(item => item.FacultyId)
            .SingleAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var result = await CoordinatorProvisioner.ProvisionAsync(dbContext, auditLog, departmentId, facultyId, request.Usernames, null, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        var delivery = credentialOptions.IsDevelopment ? PasswordDelivery.File : PasswordDelivery.Response;
        if (delivery == PasswordDelivery.File) await WriteToFileAsync(passwordFile, result, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var created = delivery == PasswordDelivery.Response
            ? result.Created
            : result.Created.Select(item => item with { TemporaryPassword = null }).ToList();
        return new CreateCoordinatorAccountsResponse(delivery, created, result.Linked, result.LinkedCourseCount);
    }

    internal static async Task WriteToFileAsync(ITemporaryPasswordFile passwordFile, ProvisionResult result, CancellationToken cancellationToken)
    {
        var credentials = result.Created
            .Where(item => item.TemporaryPassword is not null)
            .Select(item => new TemporaryCredential(item.Username, item.TemporaryPassword!))
            .ToList();
        if (credentials.Count > 0) await passwordFile.AppendAsync(credentials, cancellationToken);
    }

    private async Task EnsureAccessAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        if (!await accessPolicy.CanAddUserToDepartmentAsync(departmentId, cancellationToken))
        {
            throw new UnauthorizedAccessException("Bu bölümde koordinatör hesabı yönetme yetkiniz yok.");
        }
    }
}
