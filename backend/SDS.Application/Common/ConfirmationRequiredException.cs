// Kullanıcı onayı gerektiren ve onay ekranında gösterilecek ayrıntıyı taşıyan çakışma hatasını tanımlar.
namespace SDS.Application.Common;

public abstract class ConfirmationRequiredException(string message, object details) : InvalidOperationException(message)
{
    public object Payload { get; } = details;
}
