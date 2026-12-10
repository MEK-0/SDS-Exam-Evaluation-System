// Dönemlik bir ders için öğretim elemanının onayladığı "Dönem Değerlendirmesi ve İyileştirme Önerileri" metnini ve kaynağını tanımlar.
namespace SDS.Domain.Entities;

public sealed class TermCommentary
{
    public Guid Id { get; set; }

    public Guid CourseId { get; set; }

    public string Text { get; set; } = string.Empty;

    public string SuggestionsJson { get; set; } = "[]";

    public CommentarySource Source { get; set; }

    public string? ModelName { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public Guid? ApprovedByUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime ApprovedAt { get; set; }

    public Course Course { get; set; } = null!;
}
