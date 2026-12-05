// SDS sınav varlığını ve sınav türlerini tanımlar.
namespace SDS.Domain.Entities;

public sealed class Exam
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public Guid OpticalTemplateVersionId { get; set; }
    public ExamType ExamType { get; set; }
    public EvaluationType EvaluationType { get; set; }
    public ExamStatus Status { get; set; } = ExamStatus.Draft;
    public DateTime CreatedAt { get; set; }
    public bool MatchingCalculated { get; set; }
    public bool MatchingConfirmed { get; set; }
    public DateTime? MatchingUpdatedAt { get; set; }
    public DateOnly? ExamDate { get; set; }
    public string? EvaluationNote { get; set; }
    public Course Course { get; set; } = null!;
    public OpticalTemplateVersion OpticalTemplateVersion { get; set; } = null!;
    public ICollection<ExamImport> Imports { get; set; } = new List<ExamImport>();
    public ExamAnswerKey? AnswerKey { get; set; }
    public ICollection<QuestionLearningOutcome> QuestionLearningOutcomes { get; set; } = new List<QuestionLearningOutcome>();
    public ICollection<BookletQuestionMapping> BookletQuestionMappings { get; set; } = new List<BookletQuestionMapping>();
}

public enum ExamType
{
    Midterm,
    Final,
    MakeUp,
    Project,
    Homework,
    Practice,
    Quiz
}

public enum EvaluationType
{
    MultipleChoice,
    OpenEnded,
    Mixed
}

public enum ExamStatus
{
    Draft,
    Completed
}
