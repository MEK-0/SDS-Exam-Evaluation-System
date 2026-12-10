// Kitapçık şık eşlemesinin doğrulamasını, anahtar tutarlılık uyarısını ve analizde birleşik çeldirici dağılımını doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SDS.Application.BookletMapping;
using SDS.Application.LearningOutcomes;
using SDS.Domain.Entities;
using Xunit;

namespace SDS.Tests;

public sealed class BookletChoiceMappingTests
{
    private const string Permutation = "A>C,B>A,C>E,D>B,E>D";

    [Theory]
    [InlineData("A>C,B>A,C>E,D>B")]
    [InlineData("A>C,B>C,C>E,D>B,E>D")]
    [InlineData("A>C,B>A,C>E,D>B,E>F")]
    [InlineData("A>C,A>A,C>E,D>B,E>D")]
    [InlineData("ACBEDX")]
    public void M9_1_ChoiceMapThatIsNotAPermutationIsRejected(string value)
    {
        Assert.Throws<ArgumentException>(() => ChoiceMapping.Normalize(value));
    }

    [Fact]
    public void M9_1_ValidChoiceMapIsNormalized()
    {
        Assert.Equal(Permutation, ChoiceMapping.Normalize(" a>c, b>a ,c>e,d>b,e>d "));
        Assert.Null(ChoiceMapping.Normalize(null));
        Assert.Null(ChoiceMapping.Normalize("  "));
    }

    [Fact]
    public async Task M9_1_SavingNonPermutationChoiceMapFailsAndStoresNothing()
    {
        await using var fixture = await TwoBookletFixtureAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Outcomes.SaveBookletMappingsAsync(fixture.ExamId, Request("A>C,B>A,C>E,D>B"), default));

        Assert.Empty(fixture.Context.BookletQuestionMappings);
    }

    [Fact]
    public async Task M9_2_ChoiceMapIsStoredAndReturnedOnThePage()
    {
        await using var fixture = await TwoBookletFixtureAsync();

        var page = await fixture.Outcomes.SaveBookletMappingsAsync(fixture.ExamId, Request(Permutation), default);

        var item = page!.BookletMappings.Single().Items.Single(entry => entry.BookletQuestionNumber == 1);
        Assert.Equal(Permutation, item.ChoiceMap);
    }

    [Fact]
    public async Task M9_3_KeyAndChoiceMapMismatchProducesWarning()
    {
        await using var fixture = await TwoBookletFixtureAsync();

        var page = await fixture.Outcomes.SaveBookletMappingsAsync(fixture.ExamId, Request("A>A,B>B,C>C,D>D,E>E"), default);

        Assert.Equal(["B kitapçığı 1. soru: cevap anahtarı ile şık eşlemesi uyuşmuyor."], page!.Warnings);
    }

    [Fact]
    public async Task M9_3_ConsistentChoiceMapProducesNoWarning()
    {
        await using var fixture = await TwoBookletFixtureAsync();

        var page = await fixture.Outcomes.SaveBookletMappingsAsync(fixture.ExamId, Request("A>C,B>A,C>E,D>B,E>D"), default);

        Assert.Empty(page!.Warnings!);
    }

    [Fact]
    public async Task M9_4_DistributionMergesBookletsIntoReferenceLetters()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        await fixture.Outcomes.SaveBookletMappingsAsync(fixture.ExamId, Request(Permutation), default);
        await fixture.AddStudentAsync("001", "A", "AB");
        await fixture.AddStudentAsync("002", "A", "CB");
        await fixture.AddStudentAsync("003", "B", "BB");
        await fixture.AddStudentAsync("004", "B", "AB");

        var row = await MergedRowAsync(fixture, 1);

        Assert.Equal(4, row.ParticipatingCount);
        Assert.Equal(2, row.Choices.Single(item => item.Option == "A").Count);
        Assert.Equal(2, row.Choices.Single(item => item.Option == "C").Count);
        Assert.True(row.Choices.Single(item => item.Option == "A").IsCorrect);
        Assert.Equal(0, row.Choices.Single(item => item.Option == "B").Count);
    }

    [Fact]
    public async Task M9_4_DistributionHasSingleRowPerQuestionWithBookletBreakdown()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        await fixture.Outcomes.SaveBookletMappingsAsync(fixture.ExamId, Request(Permutation), default);
        await fixture.AddStudentAsync("001", "A", "AB");
        await fixture.AddStudentAsync("003", "B", "BB");
        await fixture.AddStudentAsync("004", "B", "AB");

        var analysis = await CompleteAndAnalyzeAsync(fixture);

        Assert.Equal([1, 2], analysis.Choices.Select(item => item.QuestionNumber));
        var row = analysis.Choices.Single(item => item.QuestionNumber == 1);
        Assert.Equal(["A", "B"], row.Booklets!.Select(item => item.BookletCode));
        var own = row.Booklets!.Single(item => item.BookletCode == "B");
        Assert.Equal(1, own.Choices.Single(item => item.Option == "B").Count);
        Assert.Equal(1, own.Choices.Single(item => item.Option == "A").Count);
        Assert.True(own.Choices.Single(item => item.Option == "B").IsCorrect);
    }

    [Fact]
    public async Task M9_5_WithoutChoiceMapLettersAreCountedAsWritten()
    {
        await using var fixture = await TwoBookletFixtureAsync();
        await fixture.AddStudentAsync("001", "A", "AB");
        await fixture.AddStudentAsync("003", "B", "BB");
        await fixture.AddStudentAsync("004", "B", "AB");

        var row = await MergedRowAsync(fixture, 1);

        Assert.Equal(2, row.Choices.Single(item => item.Option == "A").Count);
        Assert.Equal(1, row.Choices.Single(item => item.Option == "B").Count);
        Assert.Equal(3, row.ParticipatingCount);
    }

    [Fact]
    public async Task M9_5_SingleBookletExamKeepsOneRowPerQuestion()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AB")));
        await fixture.AddStudentAsync("001", "A", "AB");
        await fixture.AddStudentAsync("002", "A", "CB");

        var analysis = await CompleteAndAnalyzeAsync(fixture);

        Assert.Equal(2, analysis.Choices.Count);
        Assert.All(analysis.Choices, item => Assert.Single(item.Booklets!));
    }

    private static async Task<ScoringFixture> TwoBookletFixtureAsync()
    {
        var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 2, ("A", "AB"), ("B", "BB")));
        return fixture;
    }

    private static SaveBookletQuestionMappingsRequest Request(string choiceMap)
    {
        return new SaveBookletQuestionMappingsRequest
        {
            Mappings =
            [
                new BookletMappingInput
                {
                    ReferenceBookletCode = "A",
                    BookletCode = "B",
                    Items = [new BookletQuestionMappingItem(1, 1, choiceMap), new BookletQuestionMappingItem(2, 2)]
                }
            ]
        };
    }

    private static async Task<SDS.Application.Analysis.ChoiceDistributionResponse> MergedRowAsync(ScoringFixture fixture, int question)
    {
        var analysis = await CompleteAndAnalyzeAsync(fixture);
        return analysis.Choices.Single(item => item.QuestionNumber == question);
    }

    private static async Task<SDS.Application.Analysis.AnalysisResponse> CompleteAndAnalyzeAsync(ScoringFixture fixture)
    {
        await fixture.CalculateAsync();
        var exam = await fixture.Context.Exams.FindAsync(fixture.ExamId);
        exam!.Status = ExamStatus.Completed;
        await fixture.Context.SaveChangesAsync();
        return (await fixture.Analysis.GetAsync(fixture.ExamId, null, default))!;
    }
}
