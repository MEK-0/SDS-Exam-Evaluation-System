// Açık uçlu sınav ayarları, ham not ve soru puanı giriş modellerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Application.Common;
using SDS.Application.Grades;
using SDS.Domain.Entities;

namespace SDS.Application.OpenEnded;

public sealed record OpenEndedSettingsResponse(Guid ExamId, int QuestionCount, decimal MaximumScore, DateTime UpdatedAt, IReadOnlyList<decimal>? QuestionPoints = null);

public sealed class SaveOpenEndedSettingsRequest
{
    [Range(1, 200)]
    public int QuestionCount { get; set; }

    public decimal MaximumScore { get; set; }

    public List<decimal>? QuestionPoints { get; set; }

    public bool DistributeEqually { get; set; }

    public bool ConfirmScoreReset { get; set; }
}

public sealed record ScoreResetConfirmationResponse(int EnteredStudentCount);

public sealed class ScoreResetConfirmationRequiredException(ScoreResetConfirmationResponse details)
    : ConfirmationRequiredException($"{details.EnteredStudentCount} öğrencinin girilmiş puanı silinecek. Soru ayarlarını değiştirmek için onay verin; onay verilmeden hiçbir değişiklik yapılmadı.", details)
{
    public ScoreResetConfirmationResponse Details { get; } = details;
}

public sealed class OpenEndedGradeRequest
{
    [Range(typeof(decimal), "0", "1000000")]
    public decimal? RawScore { get; set; }

    public bool IsAbsent { get; set; }

    public string Reason { get; set; } = string.Empty;

    public bool ConfirmScoreRemoval { get; set; }
}

public sealed record ScoreRemovalConfirmationResponse(int QuestionScoreCount);

public sealed class ScoreRemovalConfirmationRequiredException(ScoreRemovalConfirmationResponse details)
    : ConfirmationRequiredException($"{details.QuestionScoreCount} soru puanı silinecek. Devam etmek için onay verin; onay verilmeden hiçbir değişiklik yapılmadı.", details)
{
    public ScoreRemovalConfirmationResponse Details { get; } = details;
}

public sealed record OverrideReplacementConfirmationResponse(int OverriddenStudentCount);

public sealed class OverrideReplacementConfirmationRequiredException(OverrideReplacementConfirmationResponse details)
    : ConfirmationRequiredException($"{details.OverriddenStudentCount} öğrencinin elle verilmiş nihai notu, soru puanlarından hesaplanan notla değiştirilecek. Devam etmek için onay verin; onay verilmeden hiçbir değişiklik yapılmadı.", details)
{
    public OverrideReplacementConfirmationResponse Details { get; } = details;
}

public sealed record OpenEndedGradeImportResponse(GradesResponse Grades, int ImportedCount, IReadOnlyCollection<string> Issues);

public sealed class QuestionScoreInput
{
    public int QuestionNumber { get; set; }

    public decimal? Points { get; set; }
}

public sealed class StudentQuestionScoresInput
{
    public Guid ImportedStudentId { get; set; }

    [Required]
    public List<QuestionScoreInput> Scores { get; set; } = [];
}

public sealed class SaveQuestionScoresRequest
{
    [Required]
    public List<StudentQuestionScoresInput> Students { get; set; } = [];

    public string Reason { get; set; } = string.Empty;

    public bool ConfirmOverrideReplacement { get; set; }
}

public sealed record QuestionMaximumResponse(int QuestionNumber, decimal MaximumPoints);

public sealed record StudentQuestionScoreResponse(int QuestionNumber, decimal? Points);

public sealed record StudentScoreRowResponse(Guid ImportedStudentId, string StudentNumber, string StudentName, GradeStatus Status, IReadOnlyList<StudentQuestionScoreResponse> Scores, decimal EnteredTotal, decimal? RawScore, decimal? AdjustedScore, bool IsEntryComplete, bool? HasOpticalRecord = null, bool HasConflict = false, decimal? OpticalScore = null, bool CanRestoreOpticalScore = false);

public sealed record QuestionScoreSheetResponse(Guid ExamId, decimal MaximumScore, bool IsFinalized, IReadOnlyList<QuestionMaximumResponse> Questions, IReadOnlyList<StudentScoreRowResponse> Students, int ConflictCount = 0);

public interface IOpenEndedService
{
    Task<OpenEndedSettingsResponse?> GetSettingsAsync(Guid examId, CancellationToken cancellationToken);
    Task<OpenEndedSettingsResponse?> SaveSettingsAsync(Guid examId, SaveOpenEndedSettingsRequest request, CancellationToken cancellationToken);
    Task<GradesResponse?> SaveGradeAsync(Guid examId, Guid studentId, OpenEndedGradeRequest request, CancellationToken cancellationToken);
    Task<OpenEndedGradeImportResponse?> ImportGradesAsync(Guid examId, Stream content, string fileName, CancellationToken cancellationToken);
    Task<QuestionScoreSheetResponse?> GetQuestionScoresAsync(Guid examId, CancellationToken cancellationToken);
    Task<QuestionScoreSheetResponse?> SaveQuestionScoresAsync(Guid examId, SaveQuestionScoresRequest request, CancellationToken cancellationToken);
    Task<byte[]?> GetQuestionScoreTemplateAsync(Guid examId, CancellationToken cancellationToken);
}
