// Kitapçık kâğıtlarının metin benzerliğiyle soru ve şık eşlemesini; sayısal şıkların karışmamasını ve belirsiz eşleşmelerin reddini doğrular.
using System.Collections.Generic;
using System.Linq;
using SDS.Application.BookletMapping;
using SDS.Application.QuestionPapers;
using Xunit;

namespace SDS.Tests;

public sealed class BookletTextMatcherTests
{
    [Fact]
    public void M9_8_ShuffledQuestionsAndOptionsAreMatched()
    {
        var reference = new[]
        {
            Question(1, "Önbellek vuruş oranı hangi değere en yakındır", "0,95", "0,5", "1", "1,05", "2"),
            Question(2, "Boru hattı hazard türlerinden biri hangisidir", "Yapısal", "Mantıksal", "Fiziksel", "Zamansal", "Dinamik"),
            Question(3, "Von Neumann mimarisinde program nerede saklanır", "Bellek", "Disk", "Yazmaç", "Önbellek", "Ağ")
        };
        var booklet = new[]
        {
            Question(1, "von neumann mimarisinde program nerede saklanır?", "Ağ", "Önbellek", "Bellek", "Yazmaç", "Disk"),
            Question(2, "Önbellek vuruş oranı hangi değere en yakındır", "2", "1,05", "0,95", "1", "0,5"),
            Question(3, "Boru hattı hazard türlerinden biri hangisidir", "Fiziksel", "Yapısal", "Dinamik", "Mantıksal", "Zamansal")
        };

        var result = BookletTextMatcher.Match(reference, booklet);

        Assert.Equal([(3, 1), (1, 2), (2, 3)], result.Pairs.Select(item => (item.ReferenceNumber, item.BookletNumber)).OrderBy(item => item.Item2));
        Assert.Empty(result.UnmatchedBookletNumbers);
        Assert.Equal("A>E,B>D,C>A,D>C,E>B", result.Pairs.Single(item => item.BookletNumber == 1).ChoiceMap);
        Assert.Equal("A>E,B>D,C>A,D>C,E>B", result.Pairs.Single(item => item.BookletNumber == 2).ChoiceMap);
        Assert.Equal("A>C,B>A,C>E,D>B,E>D", result.Pairs.Single(item => item.BookletNumber == 3).ChoiceMap);
    }

    [Fact]
    public void M9_8_NumericOptionsOneAndOnePointZeroFiveAreNotMixedUp()
    {
        var reference = Question(1, "Saat darbe süresi nedir", "1", "1,05", "2", "0,5 ns", "SIMD");
        var booklet = Question(1, "Saat darbe süresi nedir", "SIMD", "1,05", "0,5 ns", "2", "1");

        var (map, score) = BookletTextMatcher.MatchChoices(reference, booklet);

        Assert.Equal("A>E,B>B,C>D,D>C,E>A", map);
        Assert.Equal(1m, score);
    }

    [Fact]
    public void M9_8_NearIdenticalNumericOptionsDoNotMatchByJaccard()
    {
        var reference = Question(1, "Değer nedir", "1", "2", "3", "4", "5");
        var booklet = Question(1, "Değer nedir", "1,05", "2", "3", "4", "5");

        var (map, _) = BookletTextMatcher.MatchChoices(reference, booklet);

        Assert.Null(map);
    }

    [Fact]
    public void M9_8_SimilarRootQuestionsAreSeparatedByTheirOptions()
    {
        var reference = new[]
        {
            Question(1, "Flynn sınıflandırmasında tek komut akışı ve tek veri akışı hangisidir", "SISD", "SIMD", "MISD", "MIMD", "SPMD"),
            Question(2, "Flynn sınıflandırmasında tek komut akışı ve çok veri akışı hangisidir", "Vektör", "Dizi", "Ardışık", "Tek işlemci", "Bulut")
        };
        var booklet = new[]
        {
            Question(1, "Flynn sınıflandırmasında tek komut akışı ve çok veri akışı hangisidir", "Bulut", "Tek işlemci", "Dizi", "Vektör", "Ardışık"),
            Question(2, "Flynn sınıflandırmasında tek komut akışı ve tek veri akışı hangisidir", "MIMD", "SPMD", "SISD", "MISD", "SIMD")
        };

        var result = BookletTextMatcher.Match(reference, booklet);

        Assert.Equal(2, result.Pairs.Count);
        Assert.Equal(2, result.Pairs.Single(item => item.BookletNumber == 1).ReferenceNumber);
        Assert.Equal(1, result.Pairs.Single(item => item.BookletNumber == 2).ReferenceNumber);
    }

    [Fact]
    public void M9_8_QuestionWhoseOptionsAreNotAPermutationKeepsPairButHasNoChoiceMap()
    {
        var reference = new[] { Question(1, "Bellek hiyerarşisinde en hızlı katman hangisidir", "Yazmaç", "Önbellek", "Ana bellek", "Disk", "Bant") };
        var booklet = new[] { Question(1, "Bellek hiyerarşisinde en hızlı katman hangisidir", "Disk", "Bant", "Ana bellek", "Önbellek", "Bambaşka seçenek") };

        var result = BookletTextMatcher.Match(reference, booklet);

        var pair = Assert.Single(result.Pairs);
        Assert.Null(pair.ChoiceMap);
    }

    [Fact]
    public void M9_8_UnrelatedQuestionsStayUnmatched()
    {
        var reference = new[] { Question(1, "Ağ katmanları kaç tanedir", "3", "4", "5", "6", "7") };
        var booklet = new[] { Question(1, "Hangi sıralama algoritması kararlıdır", "Quick", "Heap", "Merge", "Shell", "Selection") };

        var result = BookletTextMatcher.Match(reference, booklet);

        Assert.Empty(result.Pairs);
        Assert.Equal([1], result.UnmatchedBookletNumbers);
        Assert.Equal([1], result.UnmatchedReferenceNumbers);
    }

    [Fact]
    public void M9_8_AmbiguousTwinQuestionsAreNotMatched()
    {
        var twin = new[] { "Evet", "Hayır", "Belki", "Bazen", "Asla" };
        var reference = new[] { Question(1, "Aynı soru metni burada", twin), Question(2, "Aynı soru metni burada", twin) };
        var booklet = new[] { Question(1, "Aynı soru metni burada", twin) };

        var result = BookletTextMatcher.Match(reference, booklet);

        Assert.Empty(result.Pairs);
    }

    [Fact]
    public void M9_8_ShortPreviewKeepsFirstEightyCharacters()
    {
        var text = new string('a', 120);

        var preview = BookletTextMatcher.FirstChars("  " + text + "  ", 80);

        Assert.Equal(81, preview.Length);
        Assert.EndsWith("…", preview);
    }

    private static ApprovedQuestion Question(int number, string text, params string[] options)
    {
        var parsed = options.Select((option, index) => new ParsedPaperOption(((char)('A' + index)).ToString(), option)).ToList();
        return new ApprovedQuestion(number, text, parsed, "A", 10);
    }
}
