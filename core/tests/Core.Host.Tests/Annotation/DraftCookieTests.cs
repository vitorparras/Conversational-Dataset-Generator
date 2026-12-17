using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Platform.Keys;

namespace Core.Host.Tests.Annotation;

/// <summary>The name of the cookie of the draft: one for each person and item, the same each time, and saying neither who nor what item to whoever reads the browser.</summary>
public sealed partial class DraftCookieTests
{
    private static readonly KeyDerivation Derivation = DerivationOf(0x3C);

    [Fact]
    public void NameIsTheSameEachTimeForThePersonAndTheItem() =>
        Assert.Equal(DraftCookie.NameOf(Derivation, 7, 12), DraftCookie.NameOf(DerivationOf(0x3C), 7, 12));

    [Theory]
    [InlineData(8, 12)]
    [InlineData(7, 13)]
    [InlineData(71, 2)]
    public void AnotherPersonOrAnotherItemHasAnotherName(long reader, long item) =>
        Assert.NotEqual(DraftCookie.NameOf(Derivation, 7, 12), DraftCookie.NameOf(Derivation, reader, item));

    [Fact]
    public void NameDependsOnTheKeyOfTheInstallation() =>
        Assert.NotEqual(DraftCookie.NameOf(Derivation, 7, 12), DraftCookie.NameOf(DerivationOf(0x5A), 7, 12));

    [Fact]
    public void NameCarriesOnlyADigestUnderThePrefixOfTheHost() =>
        Assert.Matches(Named(), DraftCookie.NameOf(Derivation, 123456, 987654));

    [GeneratedRegex("^__Host-rascunho-[0-9a-f]{32}$")]
    private static partial Regex Named();

    private static KeyDerivation DerivationOf(int seed)
    {
        var key = Enumerable.Range(0, MasterKey.Length).Select(index => (byte)(seed ^ ((index * 17) + 5))).ToArray();
        return new KeyDerivation(MasterKeyReading.FromBytes(key, DerivationLabels.None).Key!, DerivationLabels.None);
    }
}
