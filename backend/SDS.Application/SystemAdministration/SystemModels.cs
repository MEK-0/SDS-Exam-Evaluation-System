// Sistem Yöneticisi ekranlarının kullanıcı, kurum, teknik ayar ve bağlantı testi modellerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Application.Admin;

namespace SDS.Application.SystemAdministration;

public enum SystemAccountRole
{
    Dean,
    DepartmentHead
}

public sealed class CreateSystemAccountRequest
{
    [Required, MaxLength(80)] public string FirstName { get; set; } = string.Empty;
    [Required, MaxLength(80)] public string LastName { get; set; } = string.Empty;
    [Required, EmailAddress, MaxLength(160)] public string Username { get; set; } = string.Empty;
    [MaxLength(32)] public string? PersonnelNumber { get; set; }
    [Required] public SystemAccountRole Role { get; set; }
    public Guid? FacultyId { get; set; }
    public Guid? DepartmentId { get; set; }
}

public sealed class AssignDeanRequest
{
    [Required] public Guid UserId { get; set; }
    [Required] public Guid FacultyId { get; set; }
}

public sealed record SystemUserResponse(Guid Id, string Username, string DisplayName, bool IsActive, bool MustChangePassword, IReadOnlyCollection<string> Roles);

public sealed record SystemOrganizationResponse(IReadOnlyCollection<SystemFacultyResponse> Faculties);

public sealed record SystemFacultyResponse(Guid Id, string Name, IReadOnlyCollection<SystemPersonRef> Deans, IReadOnlyCollection<SystemDepartmentResponse> Departments);

public sealed record SystemDepartmentResponse(Guid Id, string Name, IReadOnlyCollection<SystemPersonRef> Heads);

public sealed record SystemPersonRef(Guid UserId, string DisplayName);

public sealed record TechnicalSettingsResponse(string? Provider, string Model, string? FallbackModel, bool KeyConfigured);

public sealed record AiConnectionTestResponse(bool Success, string Model, long ElapsedMilliseconds, string Message);

public interface ISystemAdminService
{
    Task<IReadOnlyCollection<SystemUserResponse>> GetUsersAsync(CancellationToken cancellationToken);

    Task<SystemOrganizationResponse> GetOrganizationAsync(CancellationToken cancellationToken);

    Task<CreateManagedUserResponse> CreateAccountAsync(CreateSystemAccountRequest request, CancellationToken cancellationToken);

    Task<CreateManagedUserResponse?> ResetPasswordAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> AssignDeanAsync(AssignDeanRequest request, CancellationToken cancellationToken);

    Task<bool> RemoveDeanAsync(Guid userId, Guid facultyId, CancellationToken cancellationToken);

    Task<bool> GrantSystemAdminAsync(Guid userId, CancellationToken cancellationToken);

    Task<TechnicalSettingsResponse> GetTechnicalSettingsAsync(CancellationToken cancellationToken);

    Task<AiConnectionTestResponse> TestAiConnectionAsync(CancellationToken cancellationToken);
}
