// Sınav sonuç raporunun hesaplanmış analizden gelen girdilerini tanımlar.
using SDS.Application.Analysis;

namespace SDS.Application.Reports;

public sealed record ReportExamQuestion(int Number, decimal Points);

public sealed record ExamReportInput(
    ReportCourseInfo Course,
    AnalysisResponse Analysis,
    IReadOnlyList<ReportExamQuestion> Questions,
    IReadOnlyDictionary<int, IReadOnlyList<ItemResponseInput>> Responses,
    int BookletCount,
    DateOnly? ExamDate,
    string? EvaluationNote,
    DateOnly ReportDate,
    ExamCommentaryReport? Commentary = null);

public sealed record ExamCommentaryReport(string Text, bool AiAssisted, string? Model);
