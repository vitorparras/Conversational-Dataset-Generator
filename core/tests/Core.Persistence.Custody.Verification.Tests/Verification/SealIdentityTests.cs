using System.Security.Cryptography;
using System.Text;
using Core.Persistence.Custody.Verification;
using Core.Platform.Keys;

namespace Core.Persistence.Tests.Verification;

/// <summary>
/// The seal that says which installation made it (#558): it carries the identifier declared and a code only the master key of that installation gives, so that a seal of another installation
/// and one that was made up are told apart from a seal of this one.
/// </summary>
public sealed class SealIdentityTests
{
    private const string Digest = "00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff";

    private static readonly Guid Here = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Elsewhere = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly ChainSeal Plain = ChainSeal.Of(new DateTimeOffset(2031, 3, 4, 5, 6, 7, TimeSpan.Zero), 3, Convert.FromHexString(Digest));

    [Fact]
    public async Task SealSignedCarriesTheInstallationInTheTextAndIsReadBackAsTheSameSeal()
    {
        var signed = await SignedAsync(Here, 1);

        Assert.StartsWith($"CDG-SELO-2|{Here}|2031-03-04T05:06:07Z|3|{Digest}|", signed.ToText(), StringComparison.Ordinal);
        Assert.Equal((signed, Here.ToString()), (ChainSeal.Read(signed.ToText()).Seal, signed.Installation));
    }

    [Fact]
    public async Task CodeOfTheSameKeyAndSealNeverChangesSinceSealsKeptOutsideDependOnIt() =>
        Assert.Equal("6da3a7fb50af007e126764d8ac1ffe74ae765daba496b05034ff7f8731bfabd2", (await SignedAsync(Here, 1)).ToText().Split('|')[5]);

    [Fact]
    public async Task SealOfThisInstallationIsNotRefused() => Assert.Null(await RefusalAsync(await SignedAsync(Here, 1)));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task SealOfAnotherInstallationIsToldAsOfAnotherWhateverItsKey(byte key) =>
        Assert.Equal(SealOutcome.OtherInstallation, await RefusalAsync(await SignedAsync(Elsewhere, key)));

    [Fact]
    public async Task SealThatClaimsThisInstallationWithoutItsKeyIsNotAuthentic() =>
        Assert.Equal(SealOutcome.NotAuthentic, await RefusalAsync(await SignedAsync(Here, 2)));

    [Theory]
    [InlineData("|3|", "|4|")]
    [InlineData("05:06:07Z", "05:06:08Z")]
    [InlineData("00112233", "00112234")]
    public async Task SealAlteredWithItsCheckMadeAgainIsNotAuthentic(string original, string altered)
    {
        var text = (await SignedAsync(Here, 1)).ToText();

        var forged = ChainSeal.Read(Rechecked(text.Replace(original, altered, StringComparison.Ordinal))).Seal;

        Assert.NotNull(forged);
        Assert.Equal(SealOutcome.NotAuthentic, await RefusalAsync(forged));
    }

    [Fact]
    public async Task SealWithAFieldCopiedWrongIsRefusedByItsCheckAndNotAsMadeUp() =>
        Assert.Equal(SealProblem.Check, ChainSeal.Read((await SignedAsync(Here, 1)).ToText().Replace("|3|", "|4|", StringComparison.Ordinal)).Problem);

    [Fact]
    public async Task SignedSealCutShortAtAnyPointIsNotRead()
    {
        var text = (await SignedAsync(Here, 1)).ToText();

        Assert.All(Enumerable.Range(0, text.Length), length => Assert.Null(ChainSeal.Read(text[..length]).Seal));
    }

    [Fact]
    public async Task SealKeptFromBeforeTheIdentifierIsNotRefused() => Assert.Null(await RefusalAsync(Plain));

    [Fact]
    public async Task WithNoMasterKeyNothingIsSigned() => _ = await Assert.ThrowsAsync<InvalidOperationException>(() => SignedAsync(Here, null));

    private static Task<ChainSeal> SignedAsync(Guid installation, byte? key) => Identity(installation, key).SignAsync(Plain, TestContext.Current.CancellationToken);

    private static Task<SealOutcome?> RefusalAsync(ChainSeal seal) => Identity(Here, 1).RefusalOfAsync(seal, TestContext.Current.CancellationToken);

    private static SealIdentity Identity(Guid installation, byte? key) => new(installation, new SealKeySource(key), reading => new KeyDerivation(reading.Key!, reading.Labels));

    private static string Rechecked(string text)
    {
        var body = text[..text.LastIndexOf('|')];
        return $"{body}|{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)).AsSpan(0, 4))}";
    }
}
