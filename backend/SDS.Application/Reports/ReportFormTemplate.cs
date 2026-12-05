// Raporların başlık bloğu, form adı ve doküman bilgilerinin tek tanım yerini sunar.
namespace SDS.Application.Reports;

public sealed record ReportFormDefinition(string FormName, string? DocumentNumber = null, string? RevisionDate = null, string? RevisionNumber = null);

public static class ReportFormTemplate
{
    public const string Country = "T.C.";
    public const string University = "SELÇUK ÜNİVERSİTESİ";

    public static ReportFormDefinition ExamAnalysis { get; } = new("SINAV BAŞARISI ANALİZ VE DEĞERLENDİRME FORMU", "TF-BM-SBA-01", "17.04.2017", "06");

    public static ReportFormDefinition GradeList { get; } = new("SINAV NOT LİSTESİ");

    public static ReportFormDefinition TermReport { get; } = new("DÖNEM DEĞERLENDİRME RAPORU");

    public static ReportFormDefinition TermComparison { get; } = new("DÖNEM KARŞILAŞTIRMA RAPORU");

    public static ReportFormDefinition StudentReport { get; } = new("ÖĞRENCİ DERS RAPORU");

    public static ReportFormDefinition OutcomeReport { get; } = new("DERS ÖĞRENME ÇIKTISI RAPORU");

    public static ReportFormDefinition SamplePapers { get; } = new("ÖRNEK SINAV KÂĞITLARI");

    public static ReportFormDefinition DepartmentReport { get; } = new("BÖLÜM DÖNEM RAPORU");

    public static ReportFormDefinition FacultyReport { get; } = new("FAKÜLTE DÖNEM RAPORU");

    public static ReportFormDefinition CourseFile { get; } = new("MÜDEK DERS DEĞERLENDİRME DOSYASI");
}
