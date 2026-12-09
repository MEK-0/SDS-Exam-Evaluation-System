// Optik form üzerindeki tüm kutu ve yuvarlakların konumlarını nokta cinsinden hesaplayan saf yerleşim hesaplayıcısı.
namespace SDS.Application.OpticalForms;

public readonly record struct FormRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double CenterX => X + Width / 2;
    public double CenterY => Y + Height / 2;

    public bool Overlaps(FormRect other)
    {
        return X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
    }

    public bool IsInside(FormRect outer)
    {
        return X >= outer.X && Y >= outer.Y && Right <= outer.Right && Bottom <= outer.Bottom;
    }
}

public enum FormBubbleKind
{
    StudentDigit,
    ExamType,
    Booklet,
    Answer
}

public enum FormSampleKind
{
    Correct,
    Tick,
    Cross,
    Half
}

public sealed record FormBubble(FormBubbleKind Kind, int Group, string Value, FormRect Bounds);

public sealed record FormLabel(string Text, FormRect Bounds);

public sealed record FormSample(FormSampleKind Kind, FormRect Bounds, FormRect LabelBounds);

public sealed record OpticalFormGeometry(
    FormRect Page,
    IReadOnlyList<FormRect> CornerMarks,
    FormRect Header,
    FormRect NameBox,
    FormRect SignatureBox,
    FormRect StudentNumberTitle,
    IReadOnlyList<FormRect> StudentNumberWriteBoxes,
    FormRect ExamTypeTitle,
    IReadOnlyList<FormLabel> ExamTypeLabels,
    FormRect? BookletTitle,
    IReadOnlyList<FormLabel> BookletLabels,
    FormRect AnswersTitle,
    IReadOnlyDictionary<int, FormRect> QuestionNumbers,
    FormRect Instructions,
    IReadOnlyList<FormSample> Samples,
    IReadOnlyList<FormBubble> Bubbles,
    IReadOnlyDictionary<int, FormRect> StatusLabels);

public static class OpticalFormLayout
{
    public const int MinimumQuestions = 1;
    public const int MaximumQuestions = 40;
    public const int DefaultQuestions = 25;
    public const int QuestionsPerColumn = 20;
    public const int StudentNumberDigits = 10;
    public const double PageWidth = 595;
    public const double PageHeight = 842;
    public const double BubbleSize = 11;

    private const double Margin = 40;
    private const double MarkSize = 14;
    private const double MarkInset = 18;
    private const double DigitColumnPitch = 24;
    private const double DigitRowPitch = 15;
    private const double WriteBoxWidth = 20;
    private const double WriteBoxHeight = 18;
    private const double TitleHeight = 12;
    private const double RightAreaX = 310;
    private const double ChoicePitch = 24;
    private const double NumberWidth = 22;
    private const double QuestionPitch = 18;
    private const double ColumnGap = 80;
    private const double AnswersTop = 368;
    private const double SampleSize = 14;
    private const double StatusLabelWidth = 30;
    private static readonly string[] Choices = ["A", "B", "C", "D", "E"];
    private static readonly (string Value, string Text)[] ExamTypes = [("Midterm", "Vize"), ("Final", "Final"), ("MakeUp", "Bütünleme")];
    private static readonly string[] Booklets = ["A", "B"];

    public static OpticalFormGeometry Create(int questionCount, bool showBooklet)
    {
        if (questionCount < MinimumQuestions || questionCount > MaximumQuestions)
        {
            throw new ArgumentException($"Soru sayısı {MinimumQuestions} ile {MaximumQuestions} arasında olmalıdır.");
        }

        var bubbles = new List<FormBubble>();
        var page = new FormRect(0, 0, PageWidth, PageHeight);
        var header = new FormRect(Margin, 40, PageWidth - 2 * Margin, 70);
        var nameBox = new FormRect(Margin, 116, 320, 44);
        var signatureBox = new FormRect(372, 116, PageWidth - Margin - 372, 44);
        var studentTitle = new FormRect(Margin, 168, DigitColumnPitch * StudentNumberDigits, TitleHeight);
        var writeBoxes = StudentNumber(bubbles);
        var examTitle = new FormRect(RightAreaX, 168, PageWidth - Margin - RightAreaX, TitleHeight);
        var examLabels = ExamTypeRow(bubbles);
        FormRect? bookletTitle = null;
        var bookletLabels = new List<FormLabel>();
        if (showBooklet)
        {
            bookletTitle = new FormRect(RightAreaX, 236, PageWidth - Margin - RightAreaX, TitleHeight);
            bookletLabels.AddRange(BookletRow(bubbles));
        }

        var answersTitle = new FormRect(Margin, AnswersTop, PageWidth - 2 * Margin, TitleHeight);
        var numbers = Answers(questionCount, bubbles);
        var instructions = new FormRect(50, 768, 270, 52);
        var samples = Samples();
        return new OpticalFormGeometry(
            page,
            CornerMarks(),
            header,
            nameBox,
            signatureBox,
            studentTitle,
            writeBoxes,
            examTitle,
            examLabels,
            bookletTitle,
            bookletLabels,
            answersTitle,
            numbers,
            instructions,
            samples,
            bubbles,
            StatusLabels(numbers));
    }

    public static IReadOnlyList<FormRect> AllElements(OpticalFormGeometry geometry)
    {
        var elements = new List<FormRect>();
        elements.AddRange(geometry.CornerMarks);
        elements.AddRange([geometry.Header, geometry.NameBox, geometry.SignatureBox, geometry.StudentNumberTitle, geometry.ExamTypeTitle, geometry.AnswersTitle, geometry.Instructions]);
        elements.AddRange(geometry.StudentNumberWriteBoxes);
        elements.AddRange(geometry.ExamTypeLabels.Select(item => item.Bounds));
        if (geometry.BookletTitle.HasValue) elements.Add(geometry.BookletTitle.Value);
        elements.AddRange(geometry.BookletLabels.Select(item => item.Bounds));
        elements.AddRange(geometry.QuestionNumbers.Values);
        elements.AddRange(geometry.StatusLabels.Values);
        elements.AddRange(geometry.Samples.SelectMany(item => new[] { item.Bounds, item.LabelBounds }));
        elements.AddRange(geometry.Bubbles.Select(item => item.Bounds));
        return elements;
    }

    private static IReadOnlyList<FormRect> CornerMarks()
    {
        var left = MarkInset;
        var right = PageWidth - MarkInset - MarkSize;
        var top = MarkInset;
        var bottom = PageHeight - MarkInset - MarkSize;
        return
        [
            new FormRect(left, top, MarkSize, MarkSize),
            new FormRect(right, top, MarkSize, MarkSize),
            new FormRect(left, bottom, MarkSize, MarkSize),
            new FormRect(right, bottom, MarkSize, MarkSize)
        ];
    }

    private static IReadOnlyList<FormRect> StudentNumber(List<FormBubble> bubbles)
    {
        var boxes = new List<FormRect>();
        var boxTop = 168 + TitleHeight + 2;
        var gridTop = boxTop + WriteBoxHeight + 3;
        for (var column = 0; column < StudentNumberDigits; column++)
        {
            var centerX = Margin + DigitColumnPitch * column + DigitColumnPitch / 2;
            boxes.Add(new FormRect(centerX - WriteBoxWidth / 2, boxTop, WriteBoxWidth, WriteBoxHeight));
            for (var digit = 0; digit < 10; digit++)
            {
                var top = gridTop + DigitRowPitch * digit;
                bubbles.Add(new FormBubble(FormBubbleKind.StudentDigit, column, digit.ToString(), Bubble(centerX, top + DigitRowPitch / 2)));
            }
        }

        return boxes;
    }

    private static IReadOnlyList<FormLabel> ExamTypeRow(List<FormBubble> bubbles)
    {
        var labels = new List<FormLabel>();
        var top = 168 + TitleHeight + 8;
        for (var index = 0; index < ExamTypes.Length; index++)
        {
            var x = RightAreaX + index * 82;
            bubbles.Add(new FormBubble(FormBubbleKind.ExamType, index, ExamTypes[index].Value, Bubble(x + BubbleSize / 2, top + 8)));
            labels.Add(new FormLabel(ExamTypes[index].Text, new FormRect(x + BubbleSize + 4, top, 62, 16)));
        }

        return labels;
    }

    private static IReadOnlyList<FormLabel> BookletRow(List<FormBubble> bubbles)
    {
        var labels = new List<FormLabel>();
        var top = 236 + TitleHeight + 8;
        for (var index = 0; index < Booklets.Length; index++)
        {
            var x = RightAreaX + index * 50;
            bubbles.Add(new FormBubble(FormBubbleKind.Booklet, index, Booklets[index], Bubble(x + BubbleSize / 2, top + 8)));
            labels.Add(new FormLabel(Booklets[index], new FormRect(x + BubbleSize + 4, top, 20, 16)));
        }

        return labels;
    }

    private static Dictionary<int, FormRect> Answers(int questionCount, List<FormBubble> bubbles)
    {
        var numbers = new Dictionary<int, FormRect>();
        var columns = (questionCount + QuestionsPerColumn - 1) / QuestionsPerColumn;
        var blockWidth = NumberWidth + Choices.Length * ChoicePitch;
        var groupWidth = columns * blockWidth + (columns - 1) * ColumnGap;
        var left = (PageWidth - groupWidth) / 2;
        var rowsTop = AnswersTop + TitleHeight + 6;
        for (var question = 1; question <= questionCount; question++)
        {
            var column = (question - 1) / QuestionsPerColumn;
            var row = (question - 1) % QuestionsPerColumn;
            var x = left + column * (blockWidth + ColumnGap);
            var centerY = rowsTop + row * QuestionPitch + QuestionPitch / 2;
            numbers[question] = new FormRect(x, centerY - 7, NumberWidth - 4, 14);
            for (var choice = 0; choice < Choices.Length; choice++)
            {
                var centerX = x + NumberWidth + choice * ChoicePitch + ChoicePitch / 2;
                bubbles.Add(new FormBubble(FormBubbleKind.Answer, question, Choices[choice], Bubble(centerX, centerY)));
            }
        }

        return numbers;
    }

    private static Dictionary<int, FormRect> StatusLabels(IReadOnlyDictionary<int, FormRect> numbers)
    {
        return numbers.ToDictionary(item => item.Key, item => new FormRect(item.Value.X - StatusLabelWidth - 4, item.Value.Y, StatusLabelWidth, item.Value.Height));
    }

    private static IReadOnlyList<FormSample> Samples()
    {
        var kinds = new[] { FormSampleKind.Correct, FormSampleKind.Tick, FormSampleKind.Cross, FormSampleKind.Half };
        var samples = new List<FormSample>();
        for (var index = 0; index < kinds.Length; index++)
        {
            var column = index % 2;
            var row = index / 2;
            var x = 340 + column * 110;
            var y = 770 + row * 24;
            samples.Add(new FormSample(kinds[index], new FormRect(x, y, SampleSize, SampleSize), new FormRect(x + SampleSize + 4, y - 1, 80, 16)));
        }

        return samples;
    }

    private static FormRect Bubble(double centerX, double centerY)
    {
        return new FormRect(centerX - BubbleSize / 2, centerY - BubbleSize / 2, BubbleSize, BubbleSize);
    }
}
