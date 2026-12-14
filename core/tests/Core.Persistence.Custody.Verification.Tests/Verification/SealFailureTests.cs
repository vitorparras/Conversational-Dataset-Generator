using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Custody;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;

namespace Core.Persistence.Tests.Verification;

/// <summary>
/// The seal of this installation that does not hold (#558): the verification records a failure with the motive and writing is refused until a copy is restored, as after a broken link.
/// A seal made before a restoration the chain recorded, and counting past the copy, only warns; the verifier that does not know the installation, as the rehearsal of a restore, never fails
/// for a seal. Each test has a database of its own, because the failing ones leave the chain broken.
/// </summary>
[Trait("Category", "Database")]
public sealed class SealFailureTests
{
    private const long Asker = 41;
    private const string Untrusted = "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; ";
    private const string Trusted = "; ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed";
    private const string Forgotten = "DELETE FROM public.custody_event WHERE step = 'verify_chain' AND reason = 'verification_failed'";
    private const string Blocked = "A verificação gravou a falha: a escrita fica bloqueada até a restauração de uma cópia.";
    private const string VerdictsConflict =
        "CREATE FUNCTION public.zqx_conflict() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = '40001'; END $$; "
        + "CREATE TRIGGER aaa_zqx_conflict BEFORE INSERT ON public.custody_event FOR EACH ROW WHEN (NEW.step = 'verify_chain') EXECUTE FUNCTION public.zqx_conflict()";

    private static readonly Guid Here = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly DateTimeOffset LongAgo = new(2021, 3, 4, 5, 6, 7, TimeSpan.Zero);

    [DatabaseFact]
    public async Task OwnSealCountingPastTheChainRecordsAFailureWithThatMotiveAndWhoAsked()
    {
        await using var database = new CustodyDatabase();
        await AppendOrdinaryAsync(database, 2);

        var verification = await VerifyAsync(database, await SignedAsync(LongAgo, 99), Here, Asker);
        var last = await LastAsync(database);

        Assert.Equal((true, SealOutcome.CountBelowSealed, CustodyOutcome.Appended), (verification.Passed, verification.Seal!.Outcome, verification.Recorded.Outcome));
        Assert.EndsWith(Blocked, verification.Seal.Statement, StringComparison.Ordinal);
        Assert.Equal((false, null, SealOutcome.CountBelowSealed, Asker), (last!.Passed, last.FirstInconsistent, last.SealFailure, last.RequestedBy));
    }

    [DatabaseFact]
    public async Task FailureTheChainDidNotTakeIsNotToldAsRecorded()
    {
        await using var database = new CustodyDatabase();
        await AppendOrdinaryAsync(database, 2);
        await database.RunAsSuperuserAsync(VerdictsConflict);

        var verification = await VerifyAsync(database, await SignedAsync(LongAgo, 99), Here, Asker);

        Assert.Equal((SealOutcome.CountBelowSealed, CustodyOutcome.Conflict), (verification.Seal!.Outcome, verification.Recorded.Outcome));
        Assert.DoesNotContain(Blocked, verification.Seal.Statement, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OwnSealWithAnotherDigestRecordsAFailureWithThatMotive()
    {
        await using var database = new CustodyDatabase();
        await AppendOrdinaryAsync(database, 2);

        _ = await VerifyAsync(database, await SignedAsync(LongAgo, 2), Here, requestedBy: null);
        var last = await LastAsync(database);

        Assert.Equal((false, SealOutcome.DigestDiffers, false), (last!.Passed, last.SealFailure, last.RequestedBy.HasValue));
    }

    [DatabaseFact]
    public async Task AfterTheFailureOfTheSealWritingIsRefusedAsAfterABrokenLink()
    {
        await using var database = new CustodyDatabase();
        await AppendOrdinaryAsync(database, 2);
        _ = await VerifyAsync(database, await SignedAsync(LongAgo, 99), Here, Asker);

        var refused = await (await database.ChainAsync()).AppendAsync(Ordinary(9), TestContext.Current.CancellationToken);

        Assert.Equal(CustodyOutcome.ChainBroken, refused.Outcome);
    }

    [DatabaseFact]
    public async Task TheCopyRestoredWithoutTheFailureTakesWritingAgain()
    {
        await using var database = new CustodyDatabase();
        await AppendOrdinaryAsync(database, 2);
        _ = await VerifyAsync(database, await SignedAsync(LongAgo, 99), Here, Asker);
        await database.RunAsSuperuserAsync($"{Untrusted}{Forgotten}{Trusted}");

        var appended = await (await database.ChainAsync()).AppendAsync(Ordinary(9), TestContext.Current.CancellationToken);

        Assert.Equal(CustodyOutcome.Appended, appended.Outcome);
    }

    [DatabaseFact]
    public async Task OwnSealMadeBeforeTheRestorationAndCountingPastTheCopyOnlyWarns()
    {
        await using var database = new CustodyDatabase();
        await RestoredAsync(database);

        var verification = await VerifyAsync(database, await SignedAsync(LongAgo, 3), Here, Asker);

        Assert.Equal(SealOutcome.DigestDiffers, verification.Seal!.Outcome);
        Assert.Contains("antes da restauração", verification.Seal.Statement, StringComparison.Ordinal);
        Assert.Equal("verification_passed", (await database.EventsAsync())[^1].Reason);
    }

    [DatabaseTheory]
    [InlineData(2, -3650)]
    [InlineData(3, 1)]
    public async Task OwnSealThatTheRestorationDoesNotExplainStillRecordsTheFailure(long events, int daysFromNow)
    {
        await using var database = new CustodyDatabase();
        await RestoredAsync(database);

        var verification = await VerifyAsync(database, await SignedAsync(DateTimeOffset.UtcNow.AddDays(daysFromNow), events), Here, Asker);

        Assert.Equal(SealOutcome.DigestDiffers, verification.Seal!.Outcome);
        Assert.Equal("verification_failed", (await database.EventsAsync())[^1].Reason);
    }

    [DatabaseTheory]
    [InlineData("22222222-2222-4222-8222-222222222222", 1, SealOutcome.OtherInstallation)]
    [InlineData("11111111-1111-4111-8111-111111111111", 2, SealOutcome.NotAuthentic)]
    public async Task SealOfAnotherOriginCountingPastTheChainRecordsNoFailure(string installation, byte key, SealOutcome outcome)
    {
        await using var database = new CustodyDatabase();
        await AppendOrdinaryAsync(database, 2);
        var seal = await Identity(Guid.Parse(installation), key).SignAsync(ChainSeal.Of(LongAgo, 99, new byte[32]), TestContext.Current.CancellationToken);

        var verification = await VerifyAsync(database, seal, Here, Asker);

        Assert.Equal(outcome, verification.Seal!.Outcome);
        Assert.DoesNotContain(Blocked, verification.Seal.Statement, StringComparison.Ordinal);
        Assert.Equal("verification_passed", (await database.EventsAsync())[^1].Reason);
    }

    [DatabaseFact]
    public async Task VerifierThatDoesNotKnowTheInstallationNeverRecordsAFailureForASeal()
    {
        await using var database = new CustodyDatabase();
        await AppendOrdinaryAsync(database, 2);

        var verification = await VerifyAsync(database, await SignedAsync(LongAgo, 99), installation: null, Asker);

        Assert.Equal(SealOutcome.CountBelowSealed, verification.Seal!.Outcome);
        Assert.Equal("verification_passed", (await database.EventsAsync())[^1].Reason);
    }

    private static SealIdentity Identity(Guid installation, byte key = 1) => new(installation, new SealKeySource(key), reading => new KeyDerivation(reading.Key!, reading.Labels));

    private static Task<ChainSeal> SignedAsync(DateTimeOffset sealedAt, long events) =>
        Identity(Here).SignAsync(ChainSeal.Of(sealedAt, events, new byte[32]), TestContext.Current.CancellationToken);

    private static async Task<ChainVerification> VerifyAsync(CustodyDatabase database, ChainSeal seal, Guid? installation, long? requestedBy) =>
        await new CustodyVerifier(await database.DataSourceAsync(), TimeProvider.System) { Identity = installation is { } id ? Identity(id) : null }
            .VerifyAsync(seal, requestedBy, TestContext.Current.CancellationToken);

    private static async Task<RecordedVerification?> LastAsync(CustodyDatabase database) =>
        await new RecordedVerificationReader(await database.DataSourceAsync()).LastAsync(TestContext.Current.CancellationToken);

    // The copy put back had two events; the restoration is the third.
    private static async Task RestoredAsync(CustodyDatabase database)
    {
        await AppendOrdinaryAsync(database, 2);
        Assert.Equal(CustodyOutcome.Appended, (await (await database.ChainAsync()).AppendAsync(
            CustodyEvent.Restored(2, true, "copy=c1;before=2;after=3"), TestContext.Current.CancellationToken)).Outcome);
    }

    private static async Task AppendOrdinaryAsync(CustodyDatabase database, int count)
    {
        var chain = await database.ChainAsync();
        for (var item = 1; item <= count; item++)
        {
            Assert.Equal(CustodyOutcome.Appended, (await chain.AppendAsync(Ordinary(item), TestContext.Current.CancellationToken)).Outcome);
        }
    }

    private static CustodyEvent Ordinary(long item) => CustodyEvent.Of(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Person, item), CustodyStep.PersonCreated, CustodyReason.AdministrativeAct);
}
