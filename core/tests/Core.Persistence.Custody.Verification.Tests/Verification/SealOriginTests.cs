using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;

namespace Core.Persistence.Tests.Verification;

/// <summary>
/// The seal against the installation that verifies (#558): the seal it makes says it is of it, one of another installation is told by its wrong origin and writes no failure, and one kept from
/// before the identifier is compared as before with the warning that its origin is not known.
/// </summary>
[Trait("Category", "Database")]
public sealed class SealOriginTests
{
    private static readonly Guid Here = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Elsewhere = Guid.Parse("22222222-2222-4222-8222-222222222222");

    [DatabaseFact]
    public async Task SealMadeAndSealRecordedCarryTheInstallationAndHold()
    {
        await using var database = new CustodyDatabase();
        var sealer = await SealerAsync(database, Identity(Here));
        var made = await sealer.MakeAsync(TestContext.Current.CancellationToken);
        var recorded = (await sealer.RecordAsync(CustodyAuthor.System, TestContext.Current.CancellationToken)).Seal!;

        var verification = await VerifyAsync(database, made);

        Assert.Equal((Here.ToString(), Here.ToString()), (made.Installation, recorded.Installation));
        Assert.Equal((SealOutcome.Holds, "A cadeia tem o evento selado, com o mesmo resumo."), (verification.Seal!.Outcome, verification.Seal.Statement));
    }

    [DatabaseFact]
    public async Task SealOfAnotherInstallationIsToldByItsOriginAndWritesNoFailure()
    {
        await using var database = new CustodyDatabase();
        var other = await (await SealerAsync(database, Identity(Elsewhere))).MakeAsync(TestContext.Current.CancellationToken);

        var verification = await VerifyAsync(database, other);

        Assert.Equal((true, SealOutcome.OtherInstallation, false), (verification.Passed, verification.Seal!.Outcome, verification.Seal.Holds));
        Assert.StartsWith("O selo é de outra instalação", verification.Seal.Statement, StringComparison.Ordinal);
        Assert.Equal("verification_passed", (await database.EventsAsync())[^1].Reason);
    }

    [DatabaseFact]
    public async Task SealThatClaimsThisInstallationWithoutItsKeyIsToldAsNotAuthenticAndWritesNoFailure()
    {
        await using var database = new CustodyDatabase();
        var forged = await (await SealerAsync(database, Identity(Here, key: 2))).MakeAsync(TestContext.Current.CancellationToken);

        var verification = await VerifyAsync(database, forged);

        Assert.Equal((true, SealOutcome.NotAuthentic, false), (verification.Passed, verification.Seal!.Outcome, verification.Seal.Holds));
        Assert.StartsWith("O selo não é autêntico", verification.Seal.Statement, StringComparison.Ordinal);
        Assert.Equal("verification_passed", (await database.EventsAsync())[^1].Reason);
    }

    [DatabaseFact]
    public async Task SealFromBeforeTheIdentifierIsComparedAndWarnsThatItsOriginIsNotKnown()
    {
        await using var database = new CustodyDatabase();
        var old = await (await SealerAsync(database, null)).MakeAsync(TestContext.Current.CancellationToken);
        var missing = ChainSeal.Of(old.SealedAt, 99, new byte[32]);

        var held = await VerifyAsync(database, old);
        var failed = await VerifyAsync(database, missing);

        Assert.Equal((SealOutcome.Holds, SealOutcome.CountBelowSealed), (held.Seal!.Outcome, failed.Seal!.Outcome));
        Assert.All([held, failed], shown => Assert.EndsWith("a origem dele não foi conferida.", shown.Seal!.Statement, StringComparison.Ordinal));
        Assert.Equal("verification_passed", (await database.EventsAsync())[^1].Reason);
    }

    private static SealIdentity Identity(Guid installation, byte key = 1) => new(installation, new SealKeySource(key), reading => new KeyDerivation(reading.Key!, reading.Labels));

    private static async Task<ChainSealer> SealerAsync(CustodyDatabase database, SealIdentity? identity) => new(await database.DataSourceAsync(), TimeProvider.System) { Identity = identity };

    private static async Task<ChainVerification> VerifyAsync(CustodyDatabase database, ChainSeal seal) =>
        await new CustodyVerifier(await database.DataSourceAsync(), TimeProvider.System) { Identity = Identity(Here) }.VerifyAsync(seal, TestContext.Current.CancellationToken);
}
