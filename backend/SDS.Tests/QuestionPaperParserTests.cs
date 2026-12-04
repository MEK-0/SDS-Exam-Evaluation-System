// T5a-06/KK5: kurgusal PDF ve Word soru kâğıtlarının kural tabanlı ayrıştırılmasını ve okunamayan alanların uydurulmadığını sınar.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SDS.Application.QuestionPapers;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace SDS.Tests;

internal static class QuestionPaperFixtures
{
    public static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "soru", name));
}

public sealed class QuestionPaperParserTests
{
    [Fact]
    public async Task KK5_Y3_7_PdfQuestionsOptionsAnswersAndPointsAreRead()
    {
        var result = await ParsePdfAsync();

        Assert.True(result.Parsed);
        var first = result.Questions.Single(item => item.Number == 1);
        Assert.Equal("Aşağıdakilerden hangisi bir sıralama algoritmasıdır?", first.Text);
        Assert.Equal(["Hızlı sıralama", "İkili arama", "Yığın", "Kuyruk"], first.Options.Select(item => item.Text));
        Assert.Equal("A", first.Answer);
        Assert.Equal(10m, first.Points);
        Assert.Empty(first.Unreadable);
    }

    [Fact]
    public async Task KK5_Y3_7_PdfTurkishCharactersSurviveExtraction()
    {
        var second = (await ParsePdfAsync()).Questions.Single(item => item.Number == 2);

        Assert.Equal("Aşağıdaki sözcüklerden hangisi büyük İ harfiyle başlar?", second.Text);
        Assert.Equal(["ışık", "şüphe", "İĞNE", "çığ", "öğüt"], second.Options.Select(item => item.Text));
        Assert.Equal("C", second.Answer);
    }

    [Fact]
    public async Task KK5_Y3_7_InlineOptionsAndAnswerKeySectionAreRead()
    {
        var third = (await ParsePdfAsync()).Questions.Single(item => item.Number == 3);

        Assert.Equal(["Dört", "Sekiz", "On", "On altı"], third.Options.Select(item => item.Text));
        Assert.Equal("B", third.Answer);
    }

    [Fact]
    public async Task KK5_Y3_9_UnreadableQuestionIsFlaggedNotInvented()
    {
        var result = await ParsePdfAsync();

        Assert.Equal([1, 2, 3, 4, 5, 6, 7], result.Questions.Select(item => item.Number));
        var missingOption = result.Questions.Single(item => item.Number == 4);
        Assert.Null(missingOption.Options.Single(item => item.Label == "C").Text);
        Assert.Contains(missingOption.Unreadable, item => item.Field == "option:C");
        var skipped = result.Questions.Single(item => item.Number == 5);
        Assert.Null(skipped.Text);
        Assert.Empty(skipped.Options);
        Assert.Null(skipped.Answer);
        Assert.Null(skipped.Points);
        Assert.Contains(skipped.Unreadable, item => item.Field == "question");
        var conflicting = result.Questions.Single(item => item.Number == 6);
        Assert.Null(conflicting.Answer);
        Assert.Contains(conflicting.Unreadable, item => item.Field == "answer" && item.Reason.Contains("Çelişen"));
        var unreadable = result.Questions.Single(item => item.Number == 7);
        Assert.Null(unreadable.Answer);
        Assert.Null(unreadable.Points);
        Assert.Contains(unreadable.Unreadable, item => item.Field == "answer");
        Assert.Contains(unreadable.Unreadable, item => item.Field == "points");
        Assert.Contains(result.Warnings, item => item.StartsWith("Sayfa 2: metin çıkarılamadı", StringComparison.Ordinal));
        Assert.Contains(result.Warnings, item => item == "Sayfa 2: görseller okunmadı.");
    }

    [Fact]
    public async Task KK5_Y3_7_WordQuestionsAndTableAnswerKeyAreRead()
    {
        var result = await ParseDocxAsync();

        Assert.True(result.Parsed);
        var first = result.Questions.Single(item => item.Number == 1);
        Assert.Equal("Aşağıdakilerden hangisi bir işletim sistemidir?", first.Text);
        Assert.Equal(["Çekirdek", "Linux", "Derleyici", "Tarayıcı"], first.Options.Select(item => item.Text));
        Assert.Equal("B", first.Answer);
        Assert.Equal(20m, first.Points);
        Assert.Equal("C", result.Questions.Single(item => item.Number == 3).Answer);
        var openEnded = result.Questions.Single(item => item.Number == 5);
        Assert.Equal("Yığın veri yapısının çalışma ilkesini açıklayınız.", openEnded.Text);
        Assert.Null(openEnded.Answer);
    }

    [Fact]
    public async Task KK5_Y3_9_WordEquationImageAndAutoNumberingAreFlagged()
    {
        var result = await ParseDocxAsync();

        var equation = result.Questions.Single(item => item.Number == 2);
        Assert.Null(equation.Options.Single(item => item.Label == "A").Text);
        Assert.Contains(equation.Unreadable, item => item.Field == "option:A" && item.Reason.Contains("Denklem"));
        Assert.Contains(result.Questions.Single(item => item.Number == 3).Unreadable, item => item.Field == "figure");
        var numbered = result.Questions.Single(item => item.Number == 4);
        Assert.Empty(numbered.Options);
        Assert.DoesNotContain("Kuyruk", numbered.Text);
        Assert.Contains(numbered.Unreadable, item => item.Field == "options" && item.Reason.Contains("Otomatik"));
        Assert.Contains(result.Warnings, item => item.Contains("otomatik numaralandırması"));
    }

    [Fact]
    public void KK5_Y3_9_RepeatedQuestionNumberIsNotMerged()
    {
        var result = Parse("1) Birinci soru", "A) a", "B) b", "2) İkinci soru", "A) c", "B) d", "1) Tekrar eden soru", "A) e");

        var first = result.Questions.Single(item => item.Number == 1);
        Assert.Null(first.Text);
        Assert.Empty(first.Options);
        Assert.Contains(first.Unreadable, item => item.Field == "question");
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void KK5_Y3_9_DecimalAndDateLinesAreNotQuestions()
    {
        var result = Parse("05.01.2027", "1) Pi sayısı yaklaşık kaçtır?", "3.14 değeri kullanılabilir.", "A) 3", "B) 4");

        var only = Assert.Single(result.Questions);
        Assert.Equal("Pi sayısı yaklaşık kaçtır? 3.14 değeri kullanılabilir.", only.Text);
    }

    [Fact]
    public void KK5_Y3_9_DocumentWithoutQuestionsFails()
    {
        var result = Parse("Yalnızca açıklama metni.");

        Assert.False(result.Parsed);
        Assert.Empty(result.Questions);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task KK5_EncryptedPdfFailsWithTurkishMessage()
    {
        var result = await new QuestionPaperParser().ParseAsync(QuestionPaperFixtures.Read("soru-parolali.pdf"), QuestionPaperFormat.Pdf, default);

        Assert.False(result.Parsed);
        Assert.Contains("parola korumalı", result.Error);
    }

    [Fact]
    public async Task KK5_PdfAbovePageLimitIsNotParsed()
    {
        var builder = new PdfDocumentBuilder();
        for (var page = 0; page <= QuestionPaperParser.MaximumPageCount; page++) builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);

        var result = await new QuestionPaperParser().ParseAsync(builder.Build(), QuestionPaperFormat.Pdf, default);

        Assert.False(result.Parsed);
        Assert.Contains("sayfa sınırını", result.Error);
    }

    private static QuestionPaperParseResult Parse(params string[] lines) => QuestionPaperTextParser.Parse(lines.Select(item => new PaperLine(item)).ToList(), []);

    private static Task<QuestionPaperParseResult> ParsePdfAsync() => new QuestionPaperParser().ParseAsync(QuestionPaperFixtures.Read("soru-kagidi.pdf"), QuestionPaperFormat.Pdf, default);

    private static Task<QuestionPaperParseResult> ParseDocxAsync() => new QuestionPaperParser().ParseAsync(QuestionPaperFixtures.Read("soru-kagidi.docx"), QuestionPaperFormat.Docx, default);
}
