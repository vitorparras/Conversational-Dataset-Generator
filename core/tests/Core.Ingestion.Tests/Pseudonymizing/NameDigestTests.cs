using Core.Ingestion.Pseudonymizing;

namespace Core.Ingestion.Tests.Pseudonymizing;

/// <summary>
/// The digest of the name of an author (issue 958, decision 0060): names compared without case and accents share it, the accent precomposed or written apart, as the language
/// service compares them; names that differ in a letter do not.
/// </summary>
public sealed class NameDigestTests
{
    [Theory]
    [InlineData("ZqxJoão", "ZqxJoao")]
    [InlineData("ZqxJoão", "zqxjoao")]
    [InlineData("ZqxJoão", "ZqxJoa\u0303o")]
    [InlineData("ZqxÉlça Ŝtȩf", "zqxelca stef")]
    public void NamesThatDifferInCaseOrAccentsShareTheirDigest(string name, string other)
    {
        Assert.Equal(MessageFacts.NameDigest(name), MessageFacts.NameDigest(other));
    }

    [Theory]
    [InlineData("ZqxJoão", "ZqxJoana")]
    [InlineData("ZqxJoão", "ZqxJoão Zqxsilva")]
    public void NamesThatDifferInALetterDoNotShareTheirDigest(string name, string other)
    {
        Assert.NotEqual(MessageFacts.NameDigest(name), MessageFacts.NameDigest(other));
    }

    [Fact]
    public void FoldingKeepsTheCaseAndDropsTheAccents()
    {
        Assert.Equal("ZqxJoao Elca", NameFolding.Folded("ZqxJoa\u0303o Élça"));
    }
}
