// Elle puanlanan bir sorudan öğrencinin aldığı puanı tanımlar.
namespace SDS.Domain.Entities;

public sealed class StudentQuestionScore
{
    public Guid Id { get; set; }
    public Guid ExamId { get; set; }
    public Guid ImportedStudentId { get; set; }
    public Guid ExamQuestionId { get; set; }
    public decimal Points { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Exam Exam { get; set; } = null!;
    public ImportedStudent ImportedStudent { get; set; } = null!;
    public ExamQuestion ExamQuestion { get; set; } = null!;
}
