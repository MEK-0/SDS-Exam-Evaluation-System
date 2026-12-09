// Optik form yerleşimini QuestPDF ile A4 dikey tek sayfa PDF olarak çizer; boş ve dolu form aynı çizicidir.
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SDS.Application.OpticalForms;

namespace SDS.Infrastructure.Reports;

public static class OpticalFormRenderer
{
    private const string FontName = "Lato";
    private const float LineWidth = 0.8f;
    private const float PageWidthPoints = (float)OpticalFormLayout.PageWidth;
    private const float PageHeightPoints = (float)OpticalFormLayout.PageHeight;
    private const string DoneColor = "#111111";

    static OpticalFormRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;
    }

    public static byte[] Render(OpticalFormContent content)
    {
        var geometry = OpticalFormLayout.Create(content.QuestionCount, content.ShowBooklet);
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(0);
            page.DefaultTextStyle(style => style.FontFamily(FontName).FontSize(8).FontColor(DoneColor));
            page.Content().Layers(layers =>
            {
                layers.PrimaryLayer().Width(PageWidthPoints).Height(PageHeightPoints);
                Draw(layers, content, geometry);
            });
        })).GeneratePdf();
    }

    private static void Draw(LayersDescriptor layers, OpticalFormContent content, OpticalFormGeometry geometry)
    {
        foreach (var mark in geometry.CornerMarks) Place(layers, mark).Background(Colors.Black);
        DrawHeader(Place(layers, geometry.Header), content.Header);
        DrawWriteBox(Place(layers, geometry.NameBox), "Adı Soyadı", content.StudentName);
        DrawWriteBox(Place(layers, geometry.SignatureBox), "İmza", null);
        Title(layers, geometry.StudentNumberTitle, "ÖĞRENCİ NO");
        DrawStudentNumber(layers, content, geometry);
        Title(layers, geometry.ExamTypeTitle, "SINAV TÜRÜ");
        foreach (var label in geometry.ExamTypeLabels) Place(layers, label.Bounds).AlignMiddle().Text(label.Text).FontSize(9);
        if (geometry.BookletTitle.HasValue) Title(layers, geometry.BookletTitle.Value, "KİTAPÇIK TÜRÜ");
        foreach (var label in geometry.BookletLabels) Place(layers, label.Bounds).AlignMiddle().Text(label.Text).FontSize(9);
        Title(layers, geometry.AnswersTitle, "CEVAPLAR");
        foreach (var number in geometry.QuestionNumbers) Place(layers, number.Value).AlignMiddle().AlignRight().Text(number.Key.ToString()).FontSize(8).Bold();
        foreach (var bubble in geometry.Bubbles) DrawBubble(layers, bubble, content);
        DrawInstructions(layers, geometry);
    }

    private static void DrawHeader(IContainer container, OpticalFormHeader header)
    {
        var faculty = string.IsNullOrWhiteSpace(header.Faculty) ? "Fakülte: ........................" : header.Faculty;
        var department = string.IsNullOrWhiteSpace(header.Department) ? "Bölüm: ........................" : header.Department;
        var course = string.IsNullOrWhiteSpace(header.CourseCode) && string.IsNullOrWhiteSpace(header.CourseName)
            ? "Ders kodu - adı: ........................"
            : $"{header.CourseCode} - {header.CourseName}";
        var period = string.IsNullOrWhiteSpace(header.AcademicYear)
            ? "Akademik yıl - dönem: ........................"
            : $"{header.AcademicYear} - {header.Term}";
        var date = header.ExamDate.HasValue ? header.ExamDate.Value.ToString("dd.MM.yyyy") : "Sınav tarihi: ..... / ..... / ..........";
        container.Column(column =>
        {
            column.Item().AlignCenter().Text(header.University).Bold().FontSize(11);
            column.Item().AlignCenter().Text($"{faculty} / {department}").FontSize(9);
            column.Item().AlignCenter().Text(course).Bold().FontSize(10);
            column.Item().AlignCenter().Text($"{period}    {date}").FontSize(9);
        });
    }

    private static void DrawWriteBox(IContainer container, string label, string? value)
    {
        container.Border(LineWidth).Padding(3).Column(column =>
        {
            column.Item().Text(label).FontSize(7).FontColor(Colors.Grey.Darken2);
            if (!string.IsNullOrWhiteSpace(value)) column.Item().Text(value).FontSize(11).Bold();
        });
    }

    private static void Title(LayersDescriptor layers, FormRect bounds, string text)
    {
        Place(layers, bounds).Text(text).Bold().FontSize(8);
    }

    private static void DrawStudentNumber(LayersDescriptor layers, OpticalFormContent content, OpticalFormGeometry geometry)
    {
        for (var column = 0; column < geometry.StudentNumberWriteBoxes.Count; column++)
        {
            var box = Place(layers, geometry.StudentNumberWriteBoxes[column]).Border(LineWidth).AlignMiddle().AlignCenter();
            if (StudentDigit(content.StudentNumber, column) is { } digit) box.Text(digit.ToString()).FontSize(10).Bold();
        }
    }

    private static char? StudentDigit(string? number, int column)
    {
        if (string.IsNullOrEmpty(number) || column >= number.Length) return null;
        return char.IsAsciiDigit(number[column]) ? number[column] : null;
    }

    private static void DrawBubble(LayersDescriptor layers, FormBubble bubble, OpticalFormContent content)
    {
        var filled = IsFilled(bubble, content);
        var ring = RingColor(bubble, content);
        var container = Place(layers, bubble.Bounds).Border(ring is null ? LineWidth : 1.6f).BorderColor(ring ?? Color.FromHex(DoneColor)).CornerRadius((float)bubble.Bounds.Width / 2);
        if (filled) container = container.Background(DoneColor);
        var text = container.AlignMiddle().AlignCenter().Text(bubble.Kind == FormBubbleKind.ExamType ? string.Empty : bubble.Value).FontSize(6.5f);
        if (filled) text.FontColor(Colors.White);
    }

    private static bool IsFilled(FormBubble bubble, OpticalFormContent content)
    {
        switch (bubble.Kind)
        {
            case FormBubbleKind.StudentDigit:
                return StudentDigit(content.StudentNumber, bubble.Group)?.ToString() == bubble.Value;
            case FormBubbleKind.ExamType:
                return content.ExamType?.ToString() == bubble.Value;
            case FormBubbleKind.Booklet:
                return string.Equals(content.Booklet, bubble.Value, StringComparison.OrdinalIgnoreCase);
            default:
                return content.Marks is not null && content.Marks.TryGetValue(bubble.Group, out var marked) && marked.Contains(bubble.Value, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static Color? RingColor(FormBubble bubble, OpticalFormContent content)
    {
        if (bubble.Kind != FormBubbleKind.Answer || content.Overlay is null || !content.Overlay.TryGetValue(bubble.Group, out var overlay)) return null;
        var isCorrectChoice = overlay.CorrectChoices.Contains(bubble.Value, StringComparison.OrdinalIgnoreCase);
        var isMarked = content.Marks is not null && content.Marks.TryGetValue(bubble.Group, out var marked) && marked.Contains(bubble.Value, StringComparison.OrdinalIgnoreCase);
        Color? ring = null;
        switch (overlay.Status)
        {
            case OpticalAnswerStatus.Cancelled:
                if (isCorrectChoice) ring = Colors.Grey.Darken1;
                break;
            case OpticalAnswerStatus.Correct:
                if (isMarked) ring = Colors.Green.Darken2;
                break;
            case OpticalAnswerStatus.Wrong:
                if (isMarked) ring = Colors.Red.Darken2;
                else if (isCorrectChoice) ring = Colors.Green.Darken2;
                break;
            default:
                if (isCorrectChoice) ring = Colors.Orange.Darken2;
                break;
        }

        return ring;
    }

    private static void DrawInstructions(LayersDescriptor layers, OpticalFormGeometry geometry)
    {
        Place(layers, geometry.Instructions).Column(column =>
        {
            column.Spacing(1);
            column.Item().Text("DOLDURMA TALİMATI").Bold().FontSize(7.5f);
            column.Item().Text("Yalnızca siyah veya koyu mavi kurşun kalem kullanın.").FontSize(7);
            column.Item().Text("Yuvarlağı tamamen doldurun; silerken kâğıdı lekelemeyin.").FontSize(7);
            column.Item().Text("Her soru için yalnızca tek yuvarlak işaretleyin.").FontSize(7);
        });
        foreach (var sample in geometry.Samples)
        {
            DrawSample(Place(layers, sample.Bounds), sample.Kind);
            Place(layers, sample.LabelBounds).AlignMiddle().Text(SampleLabel(sample.Kind)).FontSize(7);
        }
    }

    private static string SampleLabel(FormSampleKind kind)
    {
        return kind switch
        {
            FormSampleKind.Correct => "Doğru",
            FormSampleKind.Tick => "Yanlış (tik)",
            FormSampleKind.Cross => "Yanlış (çarpı)",
            _ => "Yanlış (yarım)"
        };
    }

    private static void DrawSample(IContainer container, FormSampleKind kind)
    {
        container.Svg(size => SampleSvg(kind, size.Width, size.Height));
    }

    private static string SampleSvg(FormSampleKind kind, float width, float height)
    {
        var radius = Math.Min(width, height) / 2 - 0.8f;
        var cx = width / 2;
        var cy = height / 2;
        var circle = $"<circle cx=\"{F(cx)}\" cy=\"{F(cy)}\" r=\"{F(radius)}\" fill=\"{(kind == FormSampleKind.Correct ? "#111" : "none")}\" stroke=\"#111\" stroke-width=\"0.8\"/>";
        var extra = kind switch
        {
            FormSampleKind.Tick => $"<path d=\"M {F(cx - 4)} {F(cy)} L {F(cx - 1)} {F(cy + 3.5f)} L {F(cx + 5)} {F(cy - 4)}\" fill=\"none\" stroke=\"#111\" stroke-width=\"1.2\"/>",
            FormSampleKind.Cross => $"<path d=\"M {F(cx - 4)} {F(cy - 4)} L {F(cx + 4)} {F(cy + 4)} M {F(cx + 4)} {F(cy - 4)} L {F(cx - 4)} {F(cy + 4)}\" stroke=\"#111\" stroke-width=\"1.2\"/>",
            FormSampleKind.Half => $"<path d=\"M {F(cx)} {F(cy - radius)} A {F(radius)} {F(radius)} 0 0 0 {F(cx)} {F(cy + radius)} Z\" fill=\"#111\"/>",
            _ => string.Empty
        };
        return $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{F(width)}\" height=\"{F(height)}\" viewBox=\"0 0 {F(width)} {F(height)}\">{circle}{extra}</svg>";
    }

    private static string F(float value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    private static IContainer Place(LayersDescriptor layers, FormRect bounds)
    {
        return layers.Layer()
            .OffsetX((float)bounds.X)
            .OffsetY((float)bounds.Y)
            .Width((float)bounds.Width)
            .Height((float)bounds.Height);
    }
}
