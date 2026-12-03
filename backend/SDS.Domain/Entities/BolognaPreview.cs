// Onay bekleyen Bologna içe aktarma önizlemesini temsil eder.
namespace SDS.Domain.Entities;

public sealed class BolognaPreview
{
    public Guid Id { get; set; }
    public Guid DepartmentId { get; set; }
    public LearningOutcomeSource Source { get; set; }
    public DateTime RetrievedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public string Content { get; set; } = string.Empty;
    public string CatalogFingerprint { get; set; } = string.Empty;
    public Department Department { get; set; } = null!;
}
