// Dönem değerlendirme raporuna onaylı "Dönem Değerlendirmesi ve İyileştirme Önerileri" bölümünü ekler; metin yoksa bölüm üretilmez.
namespace SDS.Application.Reports;

public static class TermCommentarySection
{
    public const string Heading = "Dönem Değerlendirmesi ve İyileştirme Önerileri";
    private const string SheetName = "Dönem Değerlendirmesi";

    public static ReportSection? Build(CommentaryReport? commentary)
    {
        return CommentarySectionBuilder.Build(commentary, Heading, SheetName);
    }
}
