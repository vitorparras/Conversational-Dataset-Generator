using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Xunit.Sdk;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// Writers of the chain that reach the same link together (issue 75): the batches repeat the opening, the acceptance and the rejection that lose,
/// so that a collision costs the caller nothing, and the batches that win are exactly the ones in the database with the chain in order.
/// </summary>
[Trait("Category", "Database")]
public sealed class IngestionBatchCollisionTests
{
    private const int Simultaneous = 8;
    private const string BatchesOfTheDomain = "SELECT count(*)::text FROM content.ingestion_batch";
    private const string ChainInOrder = "SELECT (count(*) = max(sequence) AND min(sequence) = 1)::text FROM public.custody_event";
    private const string PendingEvents = "SELECT count(*)::text FROM public.custody_event WHERE step = 'person_created' AND item_id = 9000001";
    private const string RejectedMotive = "SELECT motive FROM content.ingestion_batch WHERE id = @batch";

    [DatabaseFact]
    public async Task OpeningThatMeetsAWriterNotYetCommittedIsRepeatedAndOpensTheBatch()
    {
        await using var world = await IngestionWorld.CreateAsync();

        var opened = await ChainContention.WhilePendingAsync(
            world,
            () => IngestionWorld.BatchesOf(world).OpenAsync(new BatchOpening(IngestionWorld.Domain, IngestionWorld.Person, null), TestContext.Current.CancellationToken));

        Assert.Equal((BatchOutcome.Opened, false, "1"), (opened.Outcome, opened.Collided, await world.InDomainAsync(IngestionWorld.Domain, BatchesOfTheDomain) as string));
    }

    [DatabaseFact]
    public async Task AcceptanceThatMeetsAWriterNotYetCommittedIsRepeatedAndAcceptsTheBatch()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);

        await ReviewedBatches.ReviewCleanAsync(world.DataSource, IngestionWorld.Domain, batch, IngestionWorld.Person);

        var accepted = await ChainContention.WhilePendingAsync(
            world,
            () => IngestionWorld.BatchesOf(world).AcceptAsync(new BatchClosing(IngestionWorld.Domain, batch, CustodyAuthor.System) { Submitter = IngestionWorld.Person }, TestContext.Current.CancellationToken));

        Assert.Equal((BatchOutcome.Accepted, false), (accepted.Outcome, accepted.Collided));
    }

    [DatabaseFact]
    public async Task RejectionThatMeetsAWriterNotYetCommittedIsRepeatedAndRejectsTheBatchForTheMotiveGiven()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);

        var rejected = await ChainContention.WhilePendingAsync(world, () => IngestionWorld.RejectAsync(world, batch, "concurrent_submission"));

        var motive = await world.InDomainAsync(IngestionWorld.Domain, RejectedMotive, ("batch", batch)) as string;
        Assert.Equal((BatchOutcome.Rejected, false, "concurrent_submission"), (rejected.Outcome, rejected.Collided, motive));
    }

    [DatabaseFact]
    public async Task WriteThatEndsWithoutWaitingEndsTheWaitAndLetsThePendingEventGo()
    {
        await using var world = await IngestionWorld.CreateAsync();

        var failure = await Assert.ThrowsAsync<FailException>(() => ChainContention.WhilePendingAsync(world, () => Task.FromResult(1)));

        Assert.Equal("It ended without waiting: RanToCompletion", failure.Message);
        Assert.Equal("1", await world.AsSuperuserAsync(PendingEvents) as string);
    }

    [DatabaseFact]
    public async Task EightBatchesOpenedTogetherAreEachOpenedOrToldToTryAgainAndTheChainStaysInOrder()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batches = IngestionWorld.BatchesOf(world);

        var results = await Task.WhenAll(Enumerable.Range(0, Simultaneous).Select(_ =>
            Task.Run(() => batches.OpenAsync(new BatchOpening(IngestionWorld.Domain, IngestionWorld.Person, null), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken)));

        var opened = results.Count(result => result.Outcome == BatchOutcome.Opened);
        var told = results.Count(result => result.Collided && result.BatchId is null);
        var recorded = await world.InDomainAsync(IngestionWorld.Domain, BatchesOfTheDomain) as string;
        var inOrder = await world.ScalarAsync(ChainInOrder) as string;
        Assert.Equal((Simultaneous, opened.ToString(System.Globalization.CultureInfo.InvariantCulture), "true"), (opened + told, recorded, inOrder));
    }
}
