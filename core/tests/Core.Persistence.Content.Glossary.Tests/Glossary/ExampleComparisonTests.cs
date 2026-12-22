using Core.Persistence.Content.Glossary;

namespace Core.Persistence.Tests.Glossary;

/// <summary>How a text is made even before the example is looked for in it: the spacing and the way an accent is written tell nothing apart, and the accent itself does.</summary>
public sealed class ExampleComparisonTests
{
    [Theory]
    [InlineData("a\u0303o c\u0327a e\u0301 o\u0302 a\u0300 u\u0308", "ão ça é ô à ü")]
    [InlineData("A\u0303O C\u0327A E\u0301 O\u0302 A\u0300 U\u0308", "ÃO ÇA É Ô À Ü")]
    [InlineData("  zqx\r\n\tum   dois ", "zqx um dois")]
    public void SpacingAndTheWayAnAccentIsWrittenTellNothingApart(string written, string even) =>
        Assert.Equal((even, even), (ExampleCheck.Evened(written), ExampleCheck.Evened(even)));

    [Fact]
    public void EveryLetterComesOutAsTheOneCharacterThatUnicodeGivesIt() =>
        Assert.All(
            (string[])["A\u030AÅ", "a\u030Aå", "N\u0303Ñ", "n\u0303ñ", "Y\u0301Ý", "y\u0301ý", "y\u0308ÿ", "I\u0300Ì", "i\u0302î", "O\u0303Õ", "o\u0303õ", "C\u0327Ç"],
            pair => Assert.Equal(pair[2..], ExampleCheck.Evened(pair[..2])));

    [Fact]
    public void AccentOverALetterThatDoesNotTakeItStaysAsItWasWritten() => Assert.Equal("z\u0303qx a", ExampleCheck.Evened("z\u0303qx  a"));

    [Theory]
    [InlineData("um EXEMPLO zqx inteiro", " exemplo\nzqx ", true)]
    [InlineData("um exemplo inteiro zqx", "exemplo zqx", false)]
    [InlineData("um exemplo zqx", " ", false)]
    [InlineData("um exemplo zqx", "", false)]
    public void ExampleOccursOnlyWholeAndABlankOneNowhere(string text, string example, bool occurs) =>
        Assert.Equal(occurs, ExampleCheck.OccursIn([ExampleCheck.Evened(text)], example));

    [Fact]
    public void LettersThatDifferByTheAccentStayApart() => Assert.NotEqual(ExampleCheck.Evened("pais"), ExampleCheck.Evened("pai\u0301s"));
}
