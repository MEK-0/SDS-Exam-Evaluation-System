// Optik form çiziciye verilen üst bilgi, soru sayısı ve isteğe bağlı işaret/kontrol katmanı girdilerini tanımlar.
namespace SDS.Application.OpticalForms;

public enum OpticalExamKind
{
    Midterm,
    Final,
    MakeUp
}

public enum OpticalAnswerStatus
{
    Correct,
    Wrong,
    Blank,
    Cancelled
}

public sealed record OpticalFormHeader(
    string University,
    string? Faculty,
    string? Department,
    string? CourseCode,
    string? CourseName,
    string? AcademicYear,
    string? Term,
    DateOnly? ExamDate,
    string? ExamName = null);

public sealed record OpticalAnswerOverlay(string CorrectChoices, OpticalAnswerStatus Status);

public sealed record OpticalFormSummary(int Correct, int Wrong, int Blank, decimal? RawScore, decimal? FinalScore, string Group, bool OpticalOnly);

public sealed record OpticalFormContent(
    OpticalFormHeader Header,
    int QuestionCount,
    bool ShowBooklet,
    string? StudentName = null,
    string? StudentNumber = null,
    OpticalExamKind? ExamType = null,
    string? Booklet = null,
    IReadOnlyDictionary<int, string>? Marks = null,
    IReadOnlyDictionary<int, OpticalAnswerOverlay>? Overlay = null,
    OpticalFormSummary? Summary = null);
