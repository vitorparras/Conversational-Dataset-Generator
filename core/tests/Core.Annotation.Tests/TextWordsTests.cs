namespace Core.Annotation.Tests;

/// <summary>The words the server cuts from a text so that a person picks the one not understood: in the order of the text, each one once, whole and without the punctuation around it.</summary>
public sealed class TextWordsTests
{
    [Theory]
    [InlineData("zqx-um, \"zqxdois\" (zqxtres)!", "zqx-um|zqxdois|zqxtres")]
    [InlineData("zqx's zqx’s zqx- -zqxa 'zqxb'", "zqx's|zqx’s|zqx|zqxa|zqxb")]
    [InlineData("zqx_1 171 zqxção", "zqx_1|171|zqxção")]
    [InlineData("zqxação \U0001F600 zqx\U0001F600um ❤️", "zqxação|zqx|um")]
    [InlineData("zqx--um\nzqxdois\tzqxtres", "zqx|um|zqxdois|zqxtres")]
    public void WordsComeWholeInTheOrderOfTheText(string text, string words) => Assert.Equal(words.Split('|'), TextWords.Of(text));

    [Fact]
    public void WordRepeatedComesOnceAsItWasFirstWritten() => Assert.Equal(["Zqxa", "zqxb"], TextWords.Of("Zqxa zqxb zqxa ZQXB"));

    [Theory]
    [InlineData("")]
    [InlineData(" ... \U0001F600 _ -- ")]
    public void TextWithoutAWordHasNone(string text) => Assert.Empty(TextWords.Of(text));
}
