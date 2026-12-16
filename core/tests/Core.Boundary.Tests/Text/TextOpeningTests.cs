using Core.Boundary.Text;

namespace Core.Boundary.Tests.Text;

/// <summary>The opening of a text ends between two characters as a person sees them: never inside a surrogate pair, a joined emoji or a letter with its combining mark.</summary>
public sealed class TextOpeningTests
{
    private const string Joined = "\U0001F469\u200D\U0001F4BB";

    [Theory]
    [InlineData("abc", 4, "abc")]
    [InlineData("abc", 3, "abc")]
    [InlineData("abc", 2, "ab")]
    [InlineData("abc", 0, "")]
    [InlineData("", 3, "")]
    [InlineData("a\U0001F642b", 2, "a")]
    [InlineData("a\U0001F642b", 3, "a\U0001F642")]
    [InlineData("a" + Joined + "b", 3, "a")]
    [InlineData("a" + Joined + "b", 4, "a")]
    [InlineData("a" + Joined + "b", 6, "a" + Joined)]
    [InlineData("ae\u0301", 2, "a")]
    [InlineData(Joined, 4, "")]
    public void OpeningIsTheLongestThatFitsWithNoCharacterInHalf(string text, int longest, string expected) => Assert.Equal(expected, TextOpening.Of(text, longest));

    [Fact]
    public void NegativeLengthIsADefect() => Assert.Throws<ArgumentOutOfRangeException>(() => TextOpening.Of("abc", -1));
}
