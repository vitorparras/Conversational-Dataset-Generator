using Core.Boundary.Text;
using Core.Ingestion.Pseudonymizing;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// The digest of the name of an author (issue 958, decision 0060): names of the Latin blocks compared without case and accents share it, the accent precomposed or written apart;
/// names that differ in a letter, or in a vowel sign of another script, do not.
/// </summary>
public sealed class NameDigestTests
{
    [Theory]
    [InlineData("ZqxJoão", "ZqxJoao")]
    [InlineData("ZqxJoão", "zqxjoao")]
    [InlineData("ZqxJoão", "ZqxJoa\u0303o")]
    [InlineData("ZqxÉlça Ŝtȩf", "zqxelca stef")]
    public void NamesThatDifferInCaseOrAccentsShareTheirDigest(string name, string other) =>
        Assert.Equal(MessageFacts.NameDigest(name, new TextBoundaries()), MessageFacts.NameDigest(other, new TextBoundaries()));

    [Theory]
    [InlineData("ZqxJoão", "ZqxJoana")]
    [InlineData("ZqxJoão", "ZqxJoão Zqxsilva")]
    [InlineData("Zqx\u0915\u0941", "Zqx\u0915")]
    public void NamesThatDifferInALetterDoNotShareTheirDigest(string name, string other) =>
        Assert.NotEqual(MessageFacts.NameDigest(name, new TextBoundaries()), MessageFacts.NameDigest(other, new TextBoundaries()));

    [Fact]
    public void FoldingKeepsTheCaseAndDropsTheAccents() =>
        Assert.Equal("ZqxJoao Elca", NameFolding.Folded("ZqxJoa\u0303o Élça", new TextBoundaries()));

    [Fact]
    public void EveryAccentedLetterHasItsBaseLetter() => Assert.Equal(NameFolding.Accented.Length, NameFolding.Plain.Length);

    [Fact]
    public void FoldingGivesTheFirstAndTheLastLetterOfTheTableTheirBaseLetter() =>
        Assert.Equal("Ay", NameFolding.Folded("Àȳ", new TextBoundaries()));
}
