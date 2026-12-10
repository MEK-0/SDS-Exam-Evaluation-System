// Tamamlanmış sınav için öğretim elemanının onayladığı "Değerlendirme ve İyileştirme Önerileri" metnini ve kaynağını tanımlar.
namespace SDS.Domain.Entities;

public enum CommentarySource
{
    Manual,
    Ai,
    AiEdited
}

public sealed class ExamCommentary
{
    public Guid Id { get; set; }

    public Guid ExamId { get; set; }

    public string Text { get; set; } = string.Empty;

    public string SuggestionsJson { get; set; } = "[]";

    public CommentarySource Source { get; set; }

    public string? ModelName { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public Guid? ApprovedByUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime ApprovedAt { get; set; }

    public Exam Exam { get; set; } = null!;
}
