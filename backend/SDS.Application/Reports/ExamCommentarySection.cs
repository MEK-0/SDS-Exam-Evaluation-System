// Sınav analiz raporuna onaylı "Değerlendirme ve İyileştirme Önerileri" bölümünü ekler; metin yoksa bölüm üretilmez.
namespace SDS.Application.Reports;

public static class ExamCommentarySection
{
    public const string Heading = "Değerlendirme ve İyileştirme Önerileri";
    private const string SheetName = "Değerlendirme Önerileri";

    public static ReportSection? Build(CommentaryReport? commentary)
    {
        return CommentarySectionBuilder.Build(commentary, Heading, SheetName);
    }
}
