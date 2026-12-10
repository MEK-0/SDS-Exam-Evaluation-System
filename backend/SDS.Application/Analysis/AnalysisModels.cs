// Sınav başarı analizinin API modellerini tanımlar.
using SDS.Application.Reports;

namespace SDS.Application.Analysis;

public sealed record AnalysisResponse(
    AnalysisSummaryResponse Summary,
    AnalysisGeneralResponse General,
    IReadOnlyCollection<AnalysisStudentResponse> Students,
    AnalysisStudentDetailResponse? SelectedStudent,
    IReadOnlyCollection<ScoreDistributionResponse> ScoreDistribution,
    IReadOnlyCollection<QuestionAnalysisResponse> Questions,
    IReadOnlyCollection<ChoiceDistributionResponse> Choices,
    IReadOnlyCollection<LearningOutcomeAnalysisResponse> LearningOutcomes,
    IReadOnlyCollection<LetterCountResponse>? LetterDistribution = null,
    IReadOnlyCollection<ScoreRangeResponse>? ScoreRanges = null,
    IReadOnlyCollection<OpenEndedDistributionResponse>? OpenEndedDistributions = null);

public sealed record AnalysisSummaryResponse(int TotalStudents, int ParticipatingStudents, decimal? Average, decimal? Median, decimal? StandardDeviation, decimal? Minimum, decimal? Maximum, decimal? SuccessRate, decimal? SuccessThreshold, string? SuccessMessage, int? PassedCount = null, decimal? AverageExcludingLowScores = null, decimal? OutcomeSuccessThreshold = null, int? AbsentStudents = null);
public sealed record AnalysisGeneralResponse(string CourseCode, string CourseName, string ExamType, string ExamFormat, int QuestionCount, decimal MaximumScore);
public sealed record AnalysisStudentResponse(Guid StudentId, string StudentNumber, string StudentName, string Status, decimal? Score);
public sealed record AnalysisStudentDetailResponse(Guid StudentId, string StudentNumber, string StudentName, string Status, string? BookletCode, decimal? RawScore, decimal? AdjustedScore, int CorrectCount, int WrongCount, int BlankCount, IReadOnlyCollection<StudentQuestionResponse> Questions, IReadOnlyCollection<StudentManualQuestionResponse>? ManualQuestions = null, decimal? OpticalScore = null, decimal? ManualScore = null, IReadOnlyCollection<StudentOutcomeResponse>? LearningOutcomes = null);
public sealed record StudentOutcomeResponse(Guid Id, string Code, string Description, decimal? SuccessRate, string Status, IReadOnlyCollection<OutcomeContributionResponse> Contributions);
public sealed record StudentManualQuestionResponse(int QuestionNumber, decimal? Points, decimal MaximumPoints);
public sealed record StudentQuestionResponse(int QuestionNumber, string StudentAnswer, string AcceptedAnswer, bool IsCorrect, bool IsBlank, int DisplayNumber = 0, bool IsCancelled = false);
public sealed record ScoreDistributionResponse(string Label, int Count);
public sealed record QuestionAnalysisResponse(
    int QuestionNumber,
    decimal SuccessRate,
    int CorrectCount,
    int ParticipatingCount,
    decimal? MaximumPoints = null,
    decimal? AverageScore = null,
    int? WrongCount = null,
    int? BlankCount = null,
    decimal? CorrectRate = null,
    decimal? WrongRate = null,
    decimal? BlankRate = null,
    decimal? Difficulty = null,
    int? DifficultyLevel = null,
    decimal? Discrimination = null,
    string? DiscriminationNote = null,
    decimal? Points = null,
    decimal? MeanPoints = null);
public sealed record OpenEndedDistributionResponse(int QuestionNumber, decimal MaximumPoints, int ParticipatingCount, decimal? AverageScore, IReadOnlyCollection<OpenEndedBandResponse> Bands);
public sealed record ChoiceDistributionResponse(int QuestionNumber, string BookletCode, IReadOnlyCollection<ChoiceResponse> Choices, int BlankCount, int ParticipatingCount, int? GroupSize = null, string? GroupNote = null, IReadOnlyCollection<BookletChoiceBreakdownResponse>? Booklets = null);
public sealed record BookletChoiceBreakdownResponse(string BookletCode, int BookletQuestionNumber, IReadOnlyCollection<ChoiceResponse> Choices, int BlankCount, int ParticipatingCount);
public sealed record ChoiceResponse(string Option, int Count, decimal Percentage, bool IsCorrect, int? UpperGroupCount = null, int? LowerGroupCount = null, bool IsNonFunctional = false, bool NeedsReview = false);
public sealed record LearningOutcomeAnalysisResponse(Guid Id, string Description, IReadOnlyCollection<int> QuestionNumbers, decimal? SuccessRate, decimal DistributedPoints, IReadOnlyCollection<OutcomeQuestionShareResponse> Shares, string Code = "", string Status = "", int MeasuringQuestionCount = 0, int StudentCount = 0, decimal? RoundedSuccessRate = null, IReadOnlyCollection<OutcomeContributionResponse>? Contributions = null);
public sealed record OutcomeQuestionShareResponse(int QuestionNumber, decimal SharePercent);

public interface IAnalysisService
{
    Task<AnalysisResponse?> GetAsync(Guid examId, Guid? studentId, CancellationToken cancellationToken);
    Task<byte[]?> ExportAsync(Guid examId, CancellationToken cancellationToken);
    Task<ReportFile?> ExportAsync(Guid examId, ReportFormat format, CancellationToken cancellationToken);
}
