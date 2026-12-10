// Sınava yüklenen soru kâğıdının değişmez bir sürümünü ve dosya içeriğini tanımlar.
namespace SDS.Domain.Entities;

public sealed class QuestionPaperVersion
{
    public Guid Id { get; set; }
    public Guid ExamId { get; set; }
    public int VersionNo { get; set; }
    public string? BookletCode { get; set; }
    public string FileName { get; set; } = string.Empty;
    public QuestionPaperFormat Format { get; set; }
    public int SizeBytes { get; set; }
    public byte[] Content { get; set; } = [];
    public bool IsParseable { get; set; }
    public string? ParseError { get; set; }
    public DateTime UploadedAt { get; set; }
    public Guid? UploadedByUserId { get; set; }
    public Exam Exam { get; set; } = null!;
}

public enum QuestionPaperFormat
{
    Pdf,
    Docx
}
