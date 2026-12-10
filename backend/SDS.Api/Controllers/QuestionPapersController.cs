// Sınav soru dosyası yükleme, listeleme, indirme, ayrıştırma önizlemesi ve onay endpointlerini sunar.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDS.Application.Common;
using SDS.Application.QuestionPapers;
using SDS.Application.Security;

namespace SDS.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed class QuestionPapersController(IQuestionPaperService questionPaperService, IQuestionPaperAiService aiService) : ControllerBase
{
    private const string ExamNotFoundMessage = "Sınav bulunamadı veya erişim yetkiniz yok.";
    private const string PaperNotFoundMessage = "Sınav kağıdı bulunamadı veya erişim yetkiniz yok.";

    [HttpPost("exams/{examId:guid}/question-papers")]
    [AuditedMutation]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<QuestionPaperPreviewResponse>>> Upload(Guid examId, IFormFile? file, CancellationToken cancellationToken, [FromQuery] string? bookletCode = null)
    {
        if (file is null) throw new ArgumentException("Sınav kağıdı boş bırakılamaz.");
        await using var stream = file.OpenReadStream();
        var response = await questionPaperService.UploadAsync(examId, stream, file.FileName, cancellationToken, bookletCode);
        if (response is null) return NotFound(ApiResponse<QuestionPaperPreviewResponse>.Fail(ExamNotFoundMessage));
        var message = response.Result.Parsed ? "Sınav kağıdı yüklendi. Sonuçları kontrol edip onaylayın." : "Sınav kağıdı yüklendi ancak ayrıştırılamadı.";
        return Ok(ApiResponse<QuestionPaperPreviewResponse>.Ok(response, message));
    }

    [HttpGet("exams/{examId:guid}/question-papers")]
    public async Task<ActionResult<ApiResponse<QuestionPaperListResponse>>> List(Guid examId, CancellationToken cancellationToken)
    {
        var response = await questionPaperService.ListAsync(examId, cancellationToken);
        return response is null ? NotFound(ApiResponse<QuestionPaperListResponse>.Fail(ExamNotFoundMessage)) : Ok(ApiResponse<QuestionPaperListResponse>.Ok(response));
    }

    [HttpGet("exams/{examId:guid}/question-papers/{paperId:guid}/download")]
    public async Task<IActionResult> Download(Guid examId, Guid paperId, CancellationToken cancellationToken)
    {
        var response = await questionPaperService.DownloadAsync(examId, paperId, cancellationToken);
        if (response is null) return NotFound(ApiResponse<object>.Fail(PaperNotFoundMessage));
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(response.Content, response.ContentType, response.FileName);
    }

    [HttpGet("exams/{examId:guid}/question-papers/{paperId:guid}/preview")]
    public async Task<ActionResult<ApiResponse<QuestionPaperPreviewResponse>>> Preview(Guid examId, Guid paperId, CancellationToken cancellationToken)
    {
        var response = await questionPaperService.PreviewAsync(examId, paperId, cancellationToken);
        return response is null ? NotFound(ApiResponse<QuestionPaperPreviewResponse>.Fail(PaperNotFoundMessage)) : Ok(ApiResponse<QuestionPaperPreviewResponse>.Ok(response));
    }

    [HttpPost("exams/{examId:guid}/question-papers/{paperId:guid}/ai-parse")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<QuestionPaperAiParseResponse>>> AiParse(Guid examId, Guid paperId, CancellationToken cancellationToken)
    {
        var response = await aiService.ParseAsync(examId, paperId, cancellationToken);
        return response is null
            ? NotFound(ApiResponse<QuestionPaperAiParseResponse>.Fail(PaperNotFoundMessage))
            : Ok(ApiResponse<QuestionPaperAiParseResponse>.Ok(response, "Yapay zekâ sonucu hazır. Kontrol edip onaylayın; onaylanmadan cevap anahtarına geçmez."));
    }

    [HttpDelete("exams/{examId:guid}/question-papers/{paperId:guid}")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid examId, Guid paperId, CancellationToken cancellationToken)
    {
        var deleted = await questionPaperService.DeleteAsync(examId, paperId, cancellationToken);
        return deleted ? Ok(ApiResponse<object>.Ok(new { }, "Sınav kağıdı silindi.")) : NotFound(ApiResponse<object>.Fail(PaperNotFoundMessage));
    }

    [HttpPost("exams/{examId:guid}/question-papers/{paperId:guid}/approval")]
    [AuditedMutation]
    public async Task<ActionResult<ApiResponse<QuestionPaperApprovalResponse>>> Approve(Guid examId, Guid paperId, ApproveQuestionPaperRequest request, CancellationToken cancellationToken)
    {
        var response = await questionPaperService.ApproveAsync(examId, paperId, request, cancellationToken);
        return response is null ? NotFound(ApiResponse<QuestionPaperApprovalResponse>.Fail(PaperNotFoundMessage)) : Ok(ApiResponse<QuestionPaperApprovalResponse>.Ok(response, "Sorular onaylandı."));
    }
}
