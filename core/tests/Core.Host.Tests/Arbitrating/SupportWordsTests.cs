using Core.Host.Marking;
using Core.Persistence.Content.Arbitrating;

namespace Core.Host.Tests.Arbitrating;

/// <summary>The words a span of the support points to, cut in code points, and what is shown marked when two readings support themselves in the same text.</summary>
public sealed class SupportWordsTests
{
    // The first character is one code point written in two places of the string.
    private const string Text = "𝄞um dois três";

    [Fact]
    public void WordsAreCutInCodePoints() => Assert.Equal("um", SupportWords.Of(Text, new BlindSupport(1, 3, Stale: false)));

    [Theory]
    [InlineData(1, 3, true)]
    [InlineData(-1, 3, false)]
    [InlineData(3, 3, false)]
    [InlineData(4, 14, false)]
    public void SpanThatNoLongerPointsToTheTextGivesNoWords(int start, int end, bool stale)
    {
        var span = new BlindSupport(start, end, stale);

        Assert.Null(SupportWords.Of(Text, span));
        Assert.Equal([(Text, false)], SupportWords.Pieces(Text, [span]));
    }

    [Fact]
    public void SpanUpToTheEndOfTheTextStillPointsToIt() => Assert.Equal("três", SupportWords.Of(Text, new BlindSupport(9, 13, Stale: false)));

    [Fact]
    public void SpansThatOverlapAreMarkedOnceAndTheTextComesWhole()
    {
        BlindSupport[] spans = [new(4, 8, Stale: false), new(1, 6, Stale: false), new(4, 6, Stale: false)];

        var pieces = SupportWords.Pieces(Text, spans);

        Assert.Equal([("𝄞", false), ("um do", true), ("is", true), (" três", false)], pieces);
    }
}
