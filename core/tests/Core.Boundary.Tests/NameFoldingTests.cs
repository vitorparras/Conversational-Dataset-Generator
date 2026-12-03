using Core.Boundary.Contracts;
using Core.Boundary.Text;

namespace Core.Boundary.Tests;

/// <summary>
/// The folding of a name (decision 0060) drops the accents of the Latin blocks, precomposed or written apart, and keeps the case and any other mark,
/// such as a vowel sign of another script.
/// </summary>
public sealed class NameFoldingTests
{
    [Theory]
    [InlineData("ZqxJoa\u0303o \u00C9l\u00E7a", "ZqxJoao Elca")]
    [InlineData("Zqx\u015C\u0229f \u01FE", "ZqxSef Ø")]
    [InlineData("Zqx\u0915\u0941", "Zqx\u0915\u0941")]
    public void FoldingKeepsTheCaseAndDropsTheAccents(string name, string folded) =>
        Assert.Equal(folded, NameFolding.Folded(name, new TextBoundaries()));

    [Fact]
    public void MissingNameIsADefect() =>
        Assert.Equal("name", Assert.Throws<ArgumentNullException>(() => NameFolding.Folded(null!, new TextBoundaries())).ParamName);

    [Fact]
    public void MissingBoundariesAreADefect() =>
        Assert.Equal("boundaries", Assert.Throws<ArgumentNullException>(() => NameFolding.Folded("ZqxJoao", null!)).ParamName);
}
