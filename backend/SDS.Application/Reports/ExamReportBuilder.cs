// Sınav sonuç raporunu TF-BM-SBA-01 bölüm sırasıyla rapor modeline dönüştürür.
namespace SDS.Application.Reports;

public static class ExamReportBuilder
{
    public static ReportModel Build(ExamReportInput input)
    {
        var sections = new List<ReportSection>
        {
            ExamOverviewSection.Build(input),
            ExamStudentListSection.Build(input),
            ExamDetailSections.Questions(input.Analysis),
            ExamDetailSections.LearningOutcomes(input.Analysis)
        };
        var commentary = ExamCommentarySection.Build(input.Commentary);
        if (commentary is not null) sections.Add(commentary);
        return new ReportModel(ReportHeaderBuilder.Build(ReportFormTemplate.ExamAnalysis, input.Course), sections);
    }
}
