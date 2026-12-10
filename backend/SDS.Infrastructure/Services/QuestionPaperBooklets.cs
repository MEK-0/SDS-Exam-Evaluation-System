// Soru kâğıdı sürümlerini ve onaylarını kitapçığa göre çözer; kitapçığı olmayan eski kayıtlar sınavın referans kitapçığına sayılır.
using Microsoft.EntityFrameworkCore;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed record BookletApproval(
    string BookletCode,
    Guid ApprovalId,
    Guid PaperId,
    int VersionNo,
    DateTime ApprovedAt,
    Guid? ApprovedByUserId,
    string QuestionsJson,
    QuestionPaperParseSource Source,
    string? AiModel);

internal static class QuestionPaperBooklets
{
    public static string? ReferenceCode(IReadOnlyCollection<string> codes)
    {
        if (codes.Count == 0) return null;
        return codes.Contains("A") ? "A" : codes.OrderBy(item => item).First();
    }

    public static string? Resolve(string? paperCode, IReadOnlyCollection<string> codes)
    {
        return paperCode ?? ReferenceCode(codes);
    }

    public static async Task<List<string>> LoadCodesAsync(SdsDbContext dbContext, Guid examId, CancellationToken cancellationToken)
    {
        var optical = await dbContext.OpticalExamRecords.AsNoTracking()
            .Where(item => item.ExamImport.ExamId == examId && item.IsValid && item.BookletType != string.Empty)
            .Select(item => item.BookletType)
            .Distinct()
            .ToListAsync(cancellationToken);
        var codes = optical.Select(item => item.Trim().ToUpperInvariant()).Where(item => item.Length > 0).Distinct().OrderBy(item => item).ToList();
        return codes.Count > 0 ? codes : await LoadKeyCodesAsync(dbContext, examId, cancellationToken);
    }

    public static async Task<List<string>> LoadKeyCodesAsync(SdsDbContext dbContext, Guid examId, CancellationToken cancellationToken)
    {
        return await dbContext.ExamBooklets.AsNoTracking()
            .Where(item => item.ExamAnswerKey.ExamId == examId)
            .Select(item => item.BookletCode)
            .ToListAsync(cancellationToken);
    }

    public static async Task<Dictionary<string, BookletApproval>> LoadLatestApprovalsAsync(SdsDbContext dbContext, Guid examId, IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        var rows = await dbContext.QuestionPaperApprovals.AsNoTracking()
            .Where(item => item.QuestionPaperVersion.ExamId == examId)
            .Select(item => new
            {
                item.Id,
                item.QuestionPaperVersionId,
                item.QuestionPaperVersion.VersionNo,
                item.QuestionPaperVersion.BookletCode,
                item.ApprovedAt,
                item.ApprovedByUserId,
                item.QuestionsJson,
                item.Source,
                item.AiModel
            })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(item => Resolve(item.BookletCode, codes) ?? string.Empty)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var latest = group.OrderByDescending(item => item.ApprovedAt).First();
                    return new BookletApproval(group.Key, latest.Id, latest.QuestionPaperVersionId, latest.VersionNo, latest.ApprovedAt, latest.ApprovedByUserId, latest.QuestionsJson, latest.Source, latest.AiModel);
                });
    }

    public static async Task<Dictionary<Guid, string>> LoadReferenceApprovalJsonAsync(SdsDbContext dbContext, IReadOnlyCollection<Guid> examIds, CancellationToken cancellationToken)
    {
        var codes = await dbContext.ExamBooklets.AsNoTracking()
            .Where(item => examIds.Contains(item.ExamAnswerKey.ExamId))
            .Select(item => new { item.ExamAnswerKey.ExamId, item.BookletCode })
            .ToListAsync(cancellationToken);
        var codesByExam = codes.GroupBy(item => item.ExamId).ToDictionary(group => group.Key, group => group.Select(item => item.BookletCode).ToList());
        var approvals = await dbContext.QuestionPaperApprovals.AsNoTracking()
            .Where(item => examIds.Contains(item.QuestionPaperVersion.ExamId))
            .Select(item => new { item.QuestionPaperVersion.ExamId, item.QuestionPaperVersion.BookletCode, item.ApprovedAt, item.QuestionsJson })
            .ToListAsync(cancellationToken);
        var result = new Dictionary<Guid, string>();
        foreach (var group in approvals.GroupBy(item => item.ExamId))
        {
            var examCodes = codesByExam.GetValueOrDefault(group.Key) ?? [];
            var reference = ReferenceCode(examCodes);
            var latest = group
                .Where(item => item.BookletCode is null || reference is null || item.BookletCode == reference)
                .OrderByDescending(item => item.ApprovedAt)
                .FirstOrDefault();
            if (latest is not null) result[group.Key] = latest.QuestionsJson;
        }

        return result;
    }
}
