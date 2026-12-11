// Soru kâğıdı yükleme, ayrıştırma önizlemesi ve onay modellerini ile servis arayüzlerini tanımlar.
using System.ComponentModel.DataAnnotations;
using SDS.Domain.Entities;

namespace SDS.Application.QuestionPapers;

public sealed record UnreadableField(string Field, string Reason);
public sealed record ParsedPaperOption(string Label, string? Text);
public sealed record ParsedPaperQuestion(int Number, string? Text, IReadOnlyList<ParsedPaperOption> Options, string? Answer, decimal? Points, IReadOnlyList<UnreadableField> Unreadable, IReadOnlyList<string> Notes, int? Page = null, string? AnswerSource = null, string? AnswerEvidence = null, int? AnswerEvidencePage = null);
public sealed record QuestionPaperParseResult(bool Parsed, string? Error, IReadOnlyList<ParsedPaperQuestion> Questions, IReadOnlyList<string> Warnings, int DroppedWithoutEvidence = 0)
{
    public static QuestionPaperParseResult Failed(string error, IReadOnlyList<string>? warnings = null) => new(false, error, [], warnings ?? []);
}

public sealed class ApprovedOptionInput
{
    public string Label { get; set; } = string.Empty;
    public string? Text { get; set; }
}

public sealed class ApprovedQuestionInput
{
    public int Number { get; set; }
    public string? Text { get; set; }
    public List<ApprovedOptionInput> Options { get; set; } = [];
    public string? Answer { get; set; }
    public decimal? Points { get; set; }
}

public sealed class ApproveQuestionPaperRequest
{
    [Required] public List<ApprovedQuestionInput> Questions { get; set; } = [];
}

public sealed record QuestionPaperResponse(Guid Id, int VersionNo, string FileName, QuestionPaperFormat Format, int SizeBytes, bool IsParseable, string? ParseError, DateTime UploadedAt, string UploadedByName, string? BookletCode = null);
public sealed record ApprovedQuestion(int Number, string? Text, IReadOnlyList<ParsedPaperOption> Options, string? Answer, decimal? Points);
public sealed record QuestionPaperApprovalResponse(Guid Id, Guid QuestionPaperId, int VersionNo, DateTime ApprovedAt, string ApprovedByName, IReadOnlyList<ApprovedQuestion> Questions, QuestionPaperParseSource Source = QuestionPaperParseSource.Rule, string? AiModel = null, string? BookletCode = null, SDS.Application.BookletMapping.BookletSuggestionSummary? Suggestion = null);
public sealed record BookletPaperStatus(string BookletCode, bool IsReference, int PaperCount, QuestionPaperApprovalResponse? Approval);
public sealed record QuestionPaperListResponse(IReadOnlyList<QuestionPaperResponse> Papers, QuestionPaperApprovalResponse? Approval, IReadOnlyList<BookletPaperStatus>? Booklets = null);
public sealed record QuestionPaperPreviewResponse(QuestionPaperResponse Paper, QuestionPaperParseResult Result);
public sealed record QuestionPaperFile(byte[] Content, string ContentType, string FileName);

public sealed record QuestionPaperAiParseResponse(string Model, DateTime ParsedAt, QuestionPaperParseResult Result);

public interface IAiQuestionPaperParser
{
    Task<QuestionPaperParseResult> ParseAsync(byte[] content, QuestionPaperFormat format, CancellationToken cancellationToken);
}

public interface IQuestionPaperAiService
{
    Task<QuestionPaperAiParseResponse?> ParseAsync(Guid examId, Guid paperId, CancellationToken cancellationToken);
}

public interface IQuestionPaperParser
{
    Task<QuestionPaperParseResult> ParseAsync(byte[] content, QuestionPaperFormat format, CancellationToken cancellationToken);
}

public interface IQuestionPaperService
{
    Task<QuestionPaperPreviewResponse?> UploadAsync(Guid examId, Stream content, string fileName, CancellationToken cancellationToken, string? bookletCode = null);
    Task<QuestionPaperListResponse?> ListAsync(Guid examId, CancellationToken cancellationToken);
    Task<QuestionPaperFile?> DownloadAsync(Guid examId, Guid paperId, CancellationToken cancellationToken);
    Task<QuestionPaperPreviewResponse?> PreviewAsync(Guid examId, Guid paperId, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid examId, Guid paperId, CancellationToken cancellationToken);
    Task<QuestionPaperApprovalResponse?> ApproveAsync(Guid examId, Guid paperId, ApproveQuestionPaperRequest request, CancellationToken cancellationToken);
}
