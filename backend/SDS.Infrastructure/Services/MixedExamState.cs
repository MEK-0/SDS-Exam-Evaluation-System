// Karma sınavda açık uçlu soruları, optik dışı kalan puanlı öğrencileri ve notların güncelliğini belirler.
using Microsoft.EntityFrameworkCore;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal static class MixedExamState
{
    public static IReadOnlyList<ExamQuestion> ManualQuestions(ExamAnswerKey key)
    {
        return key.Questions.Where(item => item.Source == QuestionScoreSource.Manual && item.Points > 0).OrderBy(item => item.CanonicalQuestionNumber).ToList();
    }

    public static int OpticalQuestionCount(Exam exam, ExamAnswerKey key)
    {
        return exam.EvaluationType == EvaluationType.Mixed
            ? key.QuestionCount - key.Questions.Count(item => item.Source == QuestionScoreSource.Manual)
            : key.QuestionCount;
    }

    public static async Task<IReadOnlyList<Guid>> GetConflictStudentIdsAsync(SdsDbContext dbContext, Guid examId, CancellationToken cancellationToken)
    {
        return await dbContext.StudentMatches.AsNoTracking()
            .Where(match => match.ExamId == examId && match.ImportedStudentId != null && match.OpticalExamRecordId == null)
            .Where(match => dbContext.StudentQuestionScores.Any(score => score.ExamId == examId && score.ImportedStudentId == match.ImportedStudentId))
            .Select(match => match.ImportedStudentId!.Value)
            .ToListAsync(cancellationToken);
    }

    public static async Task EnsureReadyToCompleteAsync(SdsDbContext dbContext, Exam exam, CancellationToken cancellationToken)
    {
        var key = exam.AnswerKey!;
        var conflicts = await GetConflictStudentIdsAsync(dbContext, exam.Id, cancellationToken);
        if (conflicts.Count > 0) throw new InvalidOperationException($"{conflicts.Count} öğrenci optikte kayıtlı değil ama açık uçlu puanı var. Veri eşleştirmesini düzeltin ya da bu öğrencilerin açık uçlu puanlarını silin.");

        var questionCount = ManualQuestions(key).Count;
        var matchedIds = await dbContext.StudentMatches.AsNoTracking()
            .Where(item => item.ExamId == exam.Id && item.ImportedStudentId != null && item.OpticalExamRecordId != null)
            .Select(item => item.ImportedStudentId!.Value)
            .ToListAsync(cancellationToken);
        var scores = (await dbContext.StudentQuestionScores.AsNoTracking().Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken)).ToLookup(item => item.ImportedStudentId);
        var missingCount = matchedIds.Count(id => scores[id].Count() < questionCount);
        if (missingCount > 0) throw new InvalidOperationException($"{missingCount} öğrencinin açık uçlu puanları eksik. Sınavı tamamlamadan önce puanları girin.");

        var results = await dbContext.ExamResults.AsNoTracking().Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken);
        var studentCount = await dbContext.ExamImports.Where(item => item.ExamId == exam.Id).SelectMany(item => item.ImportedStudents).CountAsync(cancellationToken);
        var isStale = results.Count != studentCount || results.Any(result =>
            result.Status is GradeStatus.NotEntered or GradeStatus.Incomplete
            || result.CalculatedAt < exam.MatchingUpdatedAt
            || result.CalculatedAt < key.UpdatedAt
            || matchedIds.Contains(result.ImportedStudentId) != (result.Status == GradeStatus.Graded)
            || result.Status == GradeStatus.Graded && result.ManualScore != scores[result.ImportedStudentId].Sum(item => item.Points));
        if (isStale) throw new InvalidOperationException("Notlar güncel değil. Sınavı tamamlamadan önce Not Düzenleme adımında notları yeniden hesaplayın.");
    }
}
