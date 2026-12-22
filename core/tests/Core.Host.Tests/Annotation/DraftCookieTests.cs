using System.Text.RegularExpressions;
using Core.Host.Endpoints;

namespace Core.Host.Tests.Annotation;

/// <summary>The name of the cookie of the draft: one for each person and item, the same each time, and saying neither who nor what item to whoever reads the browser.</summary>
public sealed partial class DraftCookieTests
{
    private static readonly byte[] Secret = SecretOf(0x11);

    [Fact]
    public void NameIsTheSameEachTimeForThePersonAndTheItem() =>
        Assert.Equal(DraftCookie.NameOf(Secret, 7, 12), DraftCookie.NameOf(Secret, 7, 12));

    [Theory]
    [InlineData(8, 12)]
    [InlineData(7, 13)]
    [InlineData(71, 2)]
    public void AnotherPersonOrAnotherItemHasAnotherName(long reader, long item) =>
        Assert.NotEqual(DraftCookie.NameOf(Secret, 7, 12), DraftCookie.NameOf(Secret, reader, item));

    [Fact]
    public void NameDependsOnTheSecretOfTheServer() =>
        Assert.NotEqual(DraftCookie.NameOf(SecretOf(0x3C), 7, 12), DraftCookie.NameOf(SecretOf(0x5A), 7, 12));

    [Fact]
    public void NameCarriesOnlyADigestUnderThePrefixOfTheHost() =>
        Assert.Matches(Named(), DraftCookie.NameOf(Secret, 123456, 987654));

    [GeneratedRegex("^__Host-rascunho-[0-9a-f]{32}$")]
    private static partial Regex Named();

    private static byte[] SecretOf(int seed) => [.. Enumerable.Range(0, 32).Select(index => (byte)(seed ^ index))];
}
