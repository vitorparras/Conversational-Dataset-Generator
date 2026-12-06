using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The seal of this installation that the chain does not hold blocks writing, and the copy put back by the <see cref="RestoreLoader" />, the path
/// the restore mode takes, writes again: the failure stays in the database that lost its end, and the restored one starts from the copy.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredSealFailureTests
{
    private static readonly Guid Here = Guid.Parse("11111111-1111-4111-8111-111111111111");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AfterTheOwnSealFailsTheCopyRestoredTakesWritingAgain()
    {
        await using var copied = await CopiedWorld.CreateAsync();
        var identity = new SealIdentity(Here, new SyntheticKeySource([]), reading => new KeyDerivation(reading.Key!, reading.Labels));
        var seal = await identity.SignAsync(ChainSeal.Of(DateTimeOffset.UtcNow.AddDays(-1), 99, new byte[32]), Token);
        var failed = await new CustodyVerifier(copied.World.DataSource, TimeProvider.System) { Identity = identity }.VerifyAsync(seal, requestedBy: null, Token);
        await using var restored = await RestoredCopy.LoadAsync(copied);

        var blocked = await new CustodyChain(copied.World.DataSource).AppendAsync(Ordinary(), Token);
        var appended = await new CustodyChain(restored.App).AppendAsync(Ordinary(), Token);

        Assert.Equal((SealOutcome.CountBelowSealed, CustodyOutcome.Appended), (failed.Seal!.Outcome, failed.Recorded.Outcome));
        Assert.Equal((CustodyOutcome.ChainBroken, CustodyOutcome.Appended), (blocked.Outcome, appended.Outcome));
    }

    private static CustodyEvent Ordinary() => CustodyEvent.Of(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Person, 9), CustodyStep.PersonCreated, CustodyReason.AdministrativeAct);
}
