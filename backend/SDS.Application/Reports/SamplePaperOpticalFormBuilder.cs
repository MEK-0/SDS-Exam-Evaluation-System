// Örnek kâğıt yanıtını öğrenci başına dolu optik form içeriğine dönüştürür; puanlama sonucunu yeniden hesaplamaz.
using SDS.Application.OpticalForms;
using SDS.Domain.Entities;

namespace SDS.Application.Reports;

public static class SamplePaperOpticalFormBuilder
{
    private const string Choices = "ABCDE";

    public static IReadOnlyList<OpticalFormContent> Build(SamplePapersResponse samples, ReportCourseInfo course, bool anonymous, bool mixedExam)
    {
        var header = new OpticalFormHeader(
            ReportFormTemplate.University,
            course.FacultyName,
            course.DepartmentName,
            course.CourseCode,
            course.CourseName,
            course.AcademicYear,
            course.TermName,
            samples.ExamDate,
            samples.ExamTypeName);
        var forms = new List<OpticalFormContent>();
        var order = 0;
        foreach (var paper in samples.Papers)
        {
            order++;
            var answers = paper.Answers.Where(item => item.DisplayNumber > 0).OrderBy(item => item.DisplayNumber).ToList();
            if (answers.Count == 0) continue;
            forms.Add(Page(samples, paper, answers, header, anonymous ? ReportAnonymizer.Label(order) : paper.StudentName, anonymous ? null : paper.StudentNumber, mixedExam));
        }

        return forms;
    }

    private static OpticalFormContent Page(
        SamplePapersResponse samples,
        SamplePaper paper,
        IReadOnlyList<SampleAnswer> answers,
        OpticalFormHeader header,
        string name,
        string? number,
        bool mixedExam)
    {
        var count = answers.Max(item => item.DisplayNumber);
        if (count > OpticalFormLayout.MaximumQuestions)
        {
            throw new InvalidOperationException($"Optik görünümlü örnek kâğıt en fazla {OpticalFormLayout.MaximumQuestions} soruyu destekler.");
        }

        var marks = new Dictionary<int, string>();
        var overlay = new Dictionary<int, OpticalAnswerOverlay>();
        foreach (var answer in answers)
        {
            if (Choice(answer.StudentAnswer) is { } mark) marks[answer.DisplayNumber] = mark;
            overlay[answer.DisplayNumber] = new OpticalAnswerOverlay(Accepted(answer.CorrectAnswer), Status(answer));
        }

        var graded = answers.Where(item => !item.IsCancelled).ToList();
        var summary = new OpticalFormSummary(
            graded.Count(item => item.IsCorrect && !item.IsBlank),
            graded.Count(item => !item.IsCorrect && !item.IsBlank),
            graded.Count(item => item.IsBlank),
            paper.RawScore,
            paper.Score,
            paper.Level,
            mixedExam);
        return new OpticalFormContent(
            header,
            count,
            paper.BookletCode is not null,
            name,
            number,
            ExamKind(samples.ExamType),
            paper.BookletCode,
            marks,
            overlay,
            summary);
    }

    private static OpticalAnswerStatus Status(SampleAnswer answer)
    {
        if (answer.IsCancelled) return OpticalAnswerStatus.Cancelled;
        if (answer.IsBlank) return OpticalAnswerStatus.Blank;
        return answer.IsCorrect ? OpticalAnswerStatus.Correct : OpticalAnswerStatus.Wrong;
    }

    private static string? Choice(string? answer)
    {
        var text = answer?.Trim().ToUpperInvariant();
        return text is { Length: 1 } && Choices.Contains(text[0]) ? text : null;
    }

    private static string Accepted(string? accepted)
    {
        return new string((accepted ?? string.Empty).ToUpperInvariant().Where(Choices.Contains).Distinct().ToArray());
    }

    private static OpticalExamKind? ExamKind(ExamType type)
    {
        return type switch
        {
            ExamType.Midterm => OpticalExamKind.Midterm,
            ExamType.Final => OpticalExamKind.Final,
            ExamType.MakeUp => OpticalExamKind.MakeUp,
            _ => null
        };
    }
}
