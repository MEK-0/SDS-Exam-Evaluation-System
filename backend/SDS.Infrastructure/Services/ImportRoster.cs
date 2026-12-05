// Yeniden yüklemede elle girilen verileri korur, listeden çıkan öğrencileri onay ve denetim kaydıyla siler.
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Imports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal sealed class ImportRoster
{
    private readonly SdsDbContext dbContext;
    private readonly Exam exam;
    private readonly List<ExamResult> results;
    private readonly List<ProjectGradeImport> projectGrades;

    private readonly List<StudentQuestionScore> questionScores;

    private ImportRoster(SdsDbContext dbContext, Exam exam, List<ExamResult> results, List<ProjectGradeImport> projectGrades, List<StudentQuestionScore> questionScores)
    {
        this.questionScores = questionScores;
        this.dbContext = dbContext;
        this.exam = exam;
        this.results = results;
        this.projectGrades = projectGrades;
    }

    public static async Task<ImportRoster> LoadAsync(SdsDbContext dbContext, Exam exam, CancellationToken cancellationToken)
    {
        var results = await dbContext.ExamResults.Include(item => item.Adjustments).Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken);
        var projectGrades = await dbContext.ProjectGradeImports.Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken);
        var questionScores = await dbContext.StudentQuestionScores.Where(item => item.ExamId == exam.Id).ToListAsync(cancellationToken);
        return new ImportRoster(dbContext, exam, results, projectGrades, questionScores);
    }

    public GradeRemovalConfirmationResponse EnsureRemovalConfirmed(IReadOnlyCollection<ImportedStudent> removed, bool confirmed)
    {
        var summary = Describe(removed);
        if (summary.GradedStudentCount > 0 && !confirmed) throw new GradeRemovalConfirmationRequiredException(summary);
        return summary;
    }

    public async Task RemoveAsync(IReadOnlyCollection<ImportedStudent> removed, IAuditLog auditLog, CancellationToken cancellationToken)
    {
        if (removed.Count == 0) return;
        var summary = Describe(removed);
        var removedGrades = removed
            .Where(HasEnteredGrade)
            .OrderBy(item => item.StudentNumber, StringComparer.Ordinal)
            .Select(DescribeRemovedGrade)
            .ToList();
        var ids = removed.Select(item => item.Id).ToHashSet();
        dbContext.ExamResults.RemoveRange(results.Where(item => ids.Contains(item.ImportedStudentId)));
        dbContext.ProjectGradeImports.RemoveRange(projectGrades.Where(item => ids.Contains(item.ImportedStudentId)));
        dbContext.StudentQuestionScores.RemoveRange(questionScores.Where(item => ids.Contains(item.ImportedStudentId)));
        if (summary.GradedStudentCount > 0)
        {
            await auditLog.WriteAsync(AuditActions.GradedStudentsRemoved, "Exam", exam.Id, $"GradedStudents={summary.GradedStudentCount};{string.Join(';', removedGrades)}", null, null, cancellationToken, new AuditContext(CourseId: exam.CourseId));
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        results.RemoveAll(item => ids.Contains(item.ImportedStudentId));
        dbContext.ImportedStudents.RemoveRange(removed);
    }

    public async Task ResetCalculatedResultsAsync(IReadOnlyCollection<ImportedStudent> kept, CancellationToken cancellationToken)
    {
        var ids = kept.Select(item => item.Id).ToHashSet();
        var neutralizedIds = await ManualOverrideState.GetNeutralizedIdsAsync(dbContext, results, cancellationToken);
        foreach (var result in results.Where(item => ids.Contains(item.ImportedStudentId)))
        {
            if (result.Adjustments.Count == 0 && result.ManualScore == 0)
            {
                dbContext.ExamResults.Remove(result);
                continue;
            }
            result.RawScore = null;
            result.ScaledScore = null;
            if (!ManualOverrideState.HasActiveOverride(result, neutralizedIds)) result.AdjustedScore = null;
            result.Status = GradeStatus.NotEntered;
            result.UpdatedAt = DateTime.UtcNow;
        }
    }

    private GradeRemovalConfirmationResponse Describe(IReadOnlyCollection<ImportedStudent> removed)
    {
        var graded = removed.Count(HasEnteredGrade);
        return new GradeRemovalConfirmationResponse(graded, removed.Count - graded);
    }

    private string DescribeRemovedGrade(ImportedStudent student)
    {
        var score = results.SingleOrDefault(item => item.ImportedStudentId == student.Id)?.ReportedScore
            ?? projectGrades.Where(item => item.ImportedStudentId == student.Id).Select(item => (decimal?)item.ProjectScore).FirstOrDefault();
        return $"{student.StudentNumber}={score?.ToString("0.##", CultureInfo.InvariantCulture) ?? "-"}";
    }

    private bool HasEnteredGrade(ImportedStudent student)
    {
        if (projectGrades.Any(item => item.ImportedStudentId == student.Id)) return true;
        if (questionScores.Any(item => item.ImportedStudentId == student.Id)) return true;
        var result = results.SingleOrDefault(item => item.ImportedStudentId == student.Id);
        if (result is null) return false;
        if (result.Adjustments.Count > 0 || result.ManualScore != 0) return true;
        return exam.EvaluationType == EvaluationType.OpenEnded && result.Status == GradeStatus.Graded;
    }
}
