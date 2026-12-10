// İkinci kitapçık kâğıdından üretilen ve öğretim elemanı onaylayana kadar kayıtlı sayılmayan soru ile şık eşleme önerisini tanımlar.
namespace SDS.Domain.Entities;

public sealed class BookletMappingSuggestion
{
    public Guid Id { get; set; }
    public Guid ExamId { get; set; }
    public Guid ReferenceBookletId { get; set; }
    public Guid BookletId { get; set; }
    public int ReferenceQuestionNumber { get; set; }
    public int BookletQuestionNumber { get; set; }
    public string? ChoiceMap { get; set; }
    public BookletMappingSuggestionSource Source { get; set; }
    public decimal Confidence { get; set; }
    public DateTime CreatedAt { get; set; }
    public Exam Exam { get; set; } = null!;
    public ExamBooklet ReferenceBooklet { get; set; } = null!;
    public ExamBooklet Booklet { get; set; } = null!;
}

public enum BookletMappingSuggestionSource
{
    Text,
    Ai
}
