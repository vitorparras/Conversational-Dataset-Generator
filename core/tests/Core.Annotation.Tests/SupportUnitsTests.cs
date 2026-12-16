using Core.Boundary.Text;

namespace Core.Annotation.Tests;

/// <summary>
/// The pieces the server cuts for the support of a label: the whole message and each sentence, with limits in code points, and a message of one sentence with one piece only.
/// </summary>
public sealed class SupportUnitsTests
{
    private static readonly TextBoundaries Boundaries = new();

    [Theory]
    [InlineData("zqx um. zqx dois? zqx tres", "zqx um.|zqx dois?|zqx tres")]
    [InlineData("zqx um\nzqx dois\r\n\r\nzqx tres", "zqx um|zqx dois|zqx tres")]
    [InlineData("zqx \"um!\" (zqx dois...) zqx 3.5", "zqx \"um!\"|(zqx dois...)|zqx 3.5")]
    [InlineData("\U0001F600 zqx. \U0001F600\U0001F600 zqx!", "\U0001F600 zqx.|\U0001F600\U0001F600 zqx!")]
    [InlineData("  zqx um.   zqx dois.  ", "zqx um.|zqx dois.")]
    [InlineData("zqx um! zqx dois… zqx tres", "zqx um!|zqx dois…|zqx tres")]
    [InlineData("zqx 'um.' zqx “dois.” zqx ‘tres.’ zqx", "zqx 'um.'|zqx “dois.”|zqx ‘tres.’|zqx")]
    [InlineData("zqx «um.» zqx [dois.] zqx", "zqx «um.»|zqx [dois.]|zqx")]
    [InlineData("zqx \"um?\". zqx dois", "zqx \"um?\".|zqx dois")]
    public void TheWholeComesFirstThenEachSentence(string text, string sentences)
    {
        var units = SupportUnits.Of(text, Boundaries);

        Assert.Equal([text, .. sentences.Split('|')], units.Select(unit => Boundaries.Span(text, unit.Start, unit.End)));
        Assert.Equal(Enumerable.Range(SupportUnit.Whole, units.Count), units.Select(unit => unit.Number));
    }

    [Theory]
    [InlineData("zqx uma frase só")]
    [InlineData(" zqx uma frase só. ")]
    [InlineData("\U0001F600")]
    public void OneSentenceIsTheWholeAndNothingElse(string text) =>
        Assert.Equal([new SupportUnit(SupportUnit.Whole, 0, Boundaries.CodePointCount(text))], SupportUnits.Of(text, Boundaries));

    [Fact]
    public void LimitsAreCodePointsNotIndexesOfTheBrowser() =>
        Assert.Equal([new(0, 0, 6), new(1, 0, 2), new(2, 3, 6)], SupportUnits.Of("\U0001F600. \U0001F600a.", Boundaries));

    [Fact]
    public void EmptyTextHasNothingToMark() => Assert.Empty(SupportUnits.Of(string.Empty, Boundaries));
}
