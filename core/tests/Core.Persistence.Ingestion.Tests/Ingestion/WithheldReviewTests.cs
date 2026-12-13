using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// An item of the sample not cleared for the version it holds, by the services of the review: a mark at it or after it, the approval of the batch and its acceptance are refused,
/// each telling the withheld item as the reason, and none writes anything. Every test checks first that the triggers holding the clearance fire for every role, and turns none off.
/// </summary>
[Trait("Category", "Database")]
public sealed class WithheldReviewTests
{
    private const string Position = "SELECT reviewed_position FROM content.ingestion_batch WHERE id = @id";
    private const string State = "SELECT state || ',' || coalesce(reviewed_by::text, '-') FROM content.ingestion_batch WHERE id = @id";
    private const string Closings = "SELECT count(*) FROM public.custody_event WHERE step IN ('batch_reviewed', 'batch_closed')";

    /// <summary>Writes the text of the item at one place of the sample again, as it is: the write takes its clearance away, and the item is withheld.</summary>
    private const string WithholdAt =
        "UPDATE content.item_text SET sanitized_text = sanitized_text "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]";

    [DatabaseTheory]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    public async Task AMarkAtAWithheldItemOrAfterItIsRefusedAsWithheldAndMarksNothing(int withheld, int place)
    {
        await using var world = await ReviewWorldAsync();
        var batch = await DrawnAsync(world);
        for (var marked = 1; marked < withheld; marked++)
        {
            Assert.Equal(BatchReviewOutcome.Marked, (await MarkAsync(world, batch, marked)).Outcome);
        }

        _ = await world.AsSuperuserAsync(WithholdAt, ("id", batch), ("place", withheld));

        Assert.Equal(1L, await WithheldAsync(world, batch));
        for (var marked = withheld; marked < place; marked++)
        {
            Assert.Equal(BatchReviewOutcome.Withheld, (await MarkAsync(world, batch, marked)).Outcome);
        }

        var refused = await MarkAsync(world, batch, place);

        Assert.Equal((BatchReviewOutcome.Withheld, withheld - 1), (refused.Outcome, (int)(await world.AsSuperuserAsync(Position, ("id", batch)))!));
    }

    [DatabaseTheory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task AnApprovalOfASampleWithAWithheldItemIsRefusedAsWithheldEvenWhenEveryPlaceWasMarked(int place)
    {
        await using var world = await ReviewWorldAsync();
        var batch = await MarkedAsync(world);
        _ = await world.AsSuperuserAsync(WithholdAt, ("id", batch), ("place", place));
        Assert.Equal(1L, await WithheldAsync(world, batch));
        var closings = (long)(await world.AsSuperuserAsync(Closings))!;

        var refused = await new BatchApprovals(world.DataSource).ApproveAsync(
            new BatchApproval(IngestionWorld.Domain, batch, IngestionWorld.Person), TestContext.Current.CancellationToken);

        Assert.Equal(
            (BatchReviewOutcome.Withheld, "open,-", closings),
            (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (long)(await world.AsSuperuserAsync(Closings))!));
    }

    [DatabaseFact]
    public async Task AReviewWithNothingFoundOfASampleWithAnItemWithheldSinceIsNotAcceptedAndTheRefusalTellsTheWithheldItem()
    {
        await using var world = await ReviewWorldAsync();
        var batch = await MarkedAsync(world);
        Assert.Equal(
            BatchReviewOutcome.Reviewed,
            (await new BatchReviews(world.DataSource, 3).ReviewAsync(new BatchReviewing(IngestionWorld.Domain, batch, IngestionWorld.Person), TestContext.Current.CancellationToken)).Outcome);
        _ = await world.AsSuperuserAsync(WithholdAt, ("id", batch), ("place", 2));
        Assert.Equal(1L, await WithheldAsync(world, batch));
        var closings = (long)(await world.AsSuperuserAsync(Closings))!;

        var refused = await IngestionWorld.BatchesOf(world).AcceptAsync(new BatchClosing(IngestionWorld.Domain, batch, CustodyAuthor.System) { Submitter = IngestionWorld.Person }, TestContext.Current.CancellationToken);

        Assert.Equal(
            (BatchOutcome.Withheld, $"open,{IngestionWorld.Person}", closings),
            (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (long)(await world.AsSuperuserAsync(Closings))!));
    }

    /// <summary>How many items of the batch are withheld, read as the superuser.</summary>
    private static async Task<long> WithheldAsync(BatchesWorld world, long batch) => (long)(await world.AsSuperuserAsync(ItemTexts.WithheldItems, ("batch", batch)))!;

    private static async Task<BatchesWorld> ReviewWorldAsync()
    {
        var world = await IngestionWorld.CreateAsync();
        Assert.Equal(ItemTexts.ClearanceTriggersAlways, (string?)await world.AsSuperuserAsync(ItemTexts.ClearanceTriggers));
        return world;
    }

    private static Task<BatchReviewResult> MarkAsync(BatchesWorld world, long batch, int place) =>
        new SampleMarks(world.DataSource).MarkAsync(new BatchMarking(IngestionWorld.Domain, batch, IngestionWorld.Person, place), TestContext.Current.CancellationToken);

    /// <summary>A batch drawn with three pseudonymized items, every place of its sample marked.</summary>
    private static async Task<long> MarkedAsync(BatchesWorld world)
    {
        var batch = await DrawnAsync(world);
        for (var place = 1; place <= 3; place++)
        {
            Assert.Equal(BatchReviewOutcome.Marked, (await MarkAsync(world, batch, place)).Outcome);
        }

        return batch;
    }

    private static async Task<long> DrawnAsync(BatchesWorld world)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        for (var item = 0; item < 3; item++)
        {
            _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        }

        var drawn = await new BatchReviews(world.DataSource, 3).DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), TestContext.Current.CancellationToken);
        Assert.Equal(BatchReviewOutcome.Drawn, drawn.Outcome);
        return batch;
    }
}
