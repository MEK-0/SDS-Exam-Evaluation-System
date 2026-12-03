// Koordinatör hesabı açma istek/yanıt modellerini, geçici şifre sözleşmesini ve servis arayüzünü tanımlar.
using System.ComponentModel.DataAnnotations;

namespace SDS.Application.Coordinators;

public sealed record MissingCoordinatorResponse(string Username, string DisplayName, IReadOnlyCollection<string> CourseCodes);

public sealed class CreateCoordinatorAccountsRequest
{
    [Required, MinLength(1, ErrorMessage = "En az bir koordinatör seçmelisiniz.")]
    public List<string> Usernames { get; set; } = [];
}

public enum PasswordDelivery
{
    File,
    Response
}

public sealed record CoordinatorAccountResponse(Guid UserId, string Username, string DisplayName, string? TemporaryPassword);

public sealed record CreateCoordinatorAccountsResponse(
    PasswordDelivery PasswordDelivery,
    IReadOnlyCollection<CoordinatorAccountResponse> Created,
    IReadOnlyCollection<string> LinkedExisting,
    int LinkedCourseCount);

public sealed class CredentialOptions
{
    public bool IsDevelopment { get; set; }
    public string? PasswordFilePath { get; set; }
}

public sealed record TemporaryCredential(string Username, string Password);

public interface ITemporaryPasswordFile
{
    Task AppendAsync(IReadOnlyCollection<TemporaryCredential> credentials, CancellationToken cancellationToken);
}

public interface ICoordinatorAccountService
{
    Task<IReadOnlyCollection<MissingCoordinatorResponse>> GetMissingAsync(Guid departmentId, CancellationToken cancellationToken);
    Task<CreateCoordinatorAccountsResponse> CreateAccountsAsync(Guid departmentId, CreateCoordinatorAccountsRequest request, CancellationToken cancellationToken);
}
