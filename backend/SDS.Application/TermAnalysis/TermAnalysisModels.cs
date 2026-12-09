// Dönem değerlendirme raporunun API modellerini ve hesaplama sözleşmesini tanımlar.
using SDS.Application.Reports;
using SDS.Domain.Entities;

namespace SDS.Application.TermAnalysis;

public sealed record TermAnalysisResponse(TermAnalysisSummary Summary, IReadOnlyCollection<TermStudentResponse> Students, IReadOnlyCollection<TermLetterResponse> LetterDistribution, IReadOnlyCollection<TermScoreDistributionResponse> ScoreDistribution, bool IsFrozen = false, OutcomeDefinitionNotice? OutcomeNotice = null, IReadOnlyCollection<TermComponentResponse>? Components = null, int? MethodVersion = null, string? FreezeNotice = null, TermGroupInfo? Groups = null);
public sealed record TermGroupInfo(int MidtermGroupWeight, int FinalGroupWeight);
public sealed record TermComponentResponse(ExamType Component, decimal Weight, decimal? Average);
public sealed record OutcomeDefinitionNotice(string Message, IReadOnlyCollection<TermExamOutcomeVersion> Exams);
public sealed record TermExamOutcomeVersion(ExamType ExamType, int VersionNo);
public sealed record TermAnalysisSummary(int TotalStudents, int ParticipatingStudents, decimal? WeightedAverage, decimal? SuccessRate, decimal? MidtermAverage, decimal? FinalAverage, decimal? MakeUpAverage, string EffectiveExamLabel, decimal MidtermWeight, decimal FinalWeight, int? NeverAttendedStudents = null, int? PassedCount = null, decimal? Median = null, decimal? StandardDeviation = null, decimal? Minimum = null, decimal? Maximum = null, decimal? PassThreshold = null);
public sealed record TermStudentResponse(string StudentNumber, string StudentName, decimal? MidtermScore, decimal? FinalScore, decimal? MakeUpScore, decimal? EffectiveExamScore, decimal? WeightedScore, string? LetterGrade, string Status, decimal? ProjectScore = null, decimal? HomeworkScore = null, decimal? PracticeScore = null, decimal? QuizScore = null, bool? NeverAttended = null, decimal? MidtermGroupScore = null, decimal? FinalGroupScore = null);
public sealed record TermLetterResponse(string Letter, int Count);
public sealed record TermScoreDistributionResponse(string Label, int Count);
public interface ITermAnalysisService
{
    Task<TermAnalysisResponse?> GetAsync(Guid courseId, CancellationToken cancellationToken);
    Task<byte[]?> ExportAsync(Guid courseId, CancellationToken cancellationToken);
    Task<ReportFile?> ExportAsync(Guid courseId, ReportFormat format, CancellationToken cancellationToken);
}
