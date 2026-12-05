// Sınav sonuç raporunu TF-BM-SBA-01 bölüm sırasıyla rapor modeline dönüştürür.
namespace SDS.Application.Reports;

public static class ExamReportBuilder
{
    public static ReportModel Build(ExamReportInput input)
    {
        return new ReportModel(
            ReportHeaderBuilder.Build(ReportFormTemplate.ExamAnalysis, input.Course),
            [
                ExamOverviewSection.Build(input),
                ExamStudentListSection.Build(input),
                ExamDetailSections.Questions(input.Analysis),
                ExamDetailSections.LearningOutcomes(input.Analysis)
            ]);
    }
}
