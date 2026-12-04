// Bir bileşenin sınav kayıtlarından öğrenci puanını ve bütünleme ile geçerli final puanını hesaplar.
using SDS.Domain.Entities;

namespace SDS.Application.TermAnalysis;

public sealed record StudentExamScore(decimal? Score, bool IsAbsent);

public sealed record ComponentExam(bool IsCompleted, DateTime CompletedAt, IReadOnlyDictionary<string, StudentExamScore> Students);

public sealed record MakeUpScore(decimal? Score, bool IsPending);

public static class ComponentScoreCalculator
{
    public static decimal? Combine(IReadOnlyCollection<ComponentExam> exams, string studentNumber, ComponentCombineRule rule)
    {
        if (exams.Any(IsPendingDraft)) return null;
        var selected = Select(exams.Where(item => item.IsCompleted), rule);
        if (selected.Count == 0) return null;
        var values = selected.Select(exam => ValueOf(exam, studentNumber)).ToList();
        return values.Any(item => !item.HasValue) ? null : Average(values.Select(item => item!.Value));
    }

    public static MakeUpScore CombineMakeUp(IReadOnlyCollection<ComponentExam> exams, string studentNumber, ComponentCombineRule rule)
    {
        var listed = exams.Where(item => item.Students.ContainsKey(studentNumber)).ToList();
        if (listed.Any(item => !item.IsCompleted)) return new MakeUpScore(null, true);
        var selected = Select(listed, rule).Select(item => item.Students[studentNumber]).ToList();
        if (selected.Any(item => !item.IsAbsent && !item.Score.HasValue)) return new MakeUpScore(null, true);
        var scores = selected.Where(item => !item.IsAbsent).Select(item => item.Score!.Value).ToList();
        return new MakeUpScore(scores.Count == 0 ? null : Average(scores), false);
    }

    public static (decimal? Score, bool FromMakeUp) ResolveFinal(decimal? final, bool hasFinalExam, MakeUpScore makeUp, MakeUpPolicy policy)
    {
        if (makeUp.IsPending) return (null, true);
        if (!makeUp.Score.HasValue) return (final, false);
        if (policy == MakeUpPolicy.ReplacesFinal) return (makeUp.Score, true);
        if (!final.HasValue) return hasFinalExam ? (null, false) : (makeUp.Score, true);
        return makeUp.Score.Value > final.Value ? (makeUp.Score, true) : (final, false);
    }

    public static bool IsPendingDraft(ComponentExam exam)
    {
        return !exam.IsCompleted && exam.Students.Count > 0;
    }

    private static List<ComponentExam> Select(IEnumerable<ComponentExam> completed, ComponentCombineRule rule)
    {
        var ordered = completed.OrderByDescending(item => item.CompletedAt);
        return rule == ComponentCombineRule.Latest ? ordered.Take(1).ToList() : ordered.ToList();
    }

    private static decimal? ValueOf(ComponentExam exam, string studentNumber)
    {
        if (!exam.Students.TryGetValue(studentNumber, out var student)) return null;
        return student.IsAbsent ? 0 : student.Score;
    }

    private static decimal Average(IEnumerable<decimal> values)
    {
        return decimal.Round(values.Average(), 2, MidpointRounding.AwayFromZero);
    }
}
