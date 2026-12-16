using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The database itself holds the refusal of the review at a withheld item, written by hand with its events and no service in between: it takes it only at the first withheld item of the
/// sample, at a place the review reached, with its own motive and its own reason of the chain, and refuses it at an item that is not withheld, at a place the review did not reach
/// and with a motive out of the shape of the chain. Every test checks first that the triggers that hold the clearance and the one that holds each change of a batch fire always,
/// shows the withheld items before it writes, and turns none off.
/// </summary>
[Trait("Category", "Database")]
public sealed class WithheldRefusalGuardTests
{
    private const string Finding = "item_retido";
    private const string Motive = "sample_item_withheld";
    private const string Reason = "review_withheld";
    private const string Refused = "CE005";
    private const string OutOfOrder = "CE006";
    private const string NotAtWithheld = "a review stops at a withheld item only at the first withheld item of the sample, and rejects the batch with the motive of that";
    private const string NotReached = "a batch passes from open to accepted or to rejected, once, and its sample is drawn, marked place by place and reviewed once; nothing else of it changes";
    private const string NotItsEvent = "a batch changes only with the event of the change, with the same outcome and motive, in the same transaction";
    private const string State = "SELECT state || ',' || coalesce(motive, '-') FROM content.ingestion_batch WHERE id = @id";

    private const string WithholdAt =
        "UPDATE content.item_text SET sanitized_text = sanitized_text "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]";

    private const string ReviewEvents =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (@person, 'ingestion_batch', @id, 'batch_reviewed', @reason); "
        + "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) VALUES (@person, 'ingestion_batch', @id, 'batch_closed', 'batch_rejected', @motive)";

    private const string Review =
        "UPDATE content.ingestion_batch SET reviewed_by = @person, review_finding = @finding, finding_position = @place, state = 'rejected', motive = @motive WHERE id = @id RETURNING state";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(0, new[] { 1 }, 1)]
    [InlineData(1, new[] { 2 }, 2)]
    [InlineData(3, new[] { 2, 3 }, 2)]
    public Task TheRefusalAtTheFirstWithheldItemTheReviewReachedIsTakenWithItsMotiveAndReason(int marked, int[] withheld, int place)
    {
        ArgumentNullException.ThrowIfNull(withheld);
        return RefusalTakenAsync(marked, withheld, place);
    }

    private static async Task RefusalTakenAsync(int marked, int[] withheld, int place)
    {
        await using var world = await GuardWorldAsync();
        var batch = await DrawnAsync(world, marked, withheld);

        Assert.Equal("rejected", await RefuseAsync(world, batch, place, (Reason, Motive)));
    }

    [DatabaseTheory]
    [InlineData(0, new int[0], 1, Reason, Motive, Refused, NotAtWithheld)]
    [InlineData(1, new[] { 2 }, 1, Reason, Motive, Refused, NotAtWithheld)]
    [InlineData(3, new[] { 1, 3 }, 3, Reason, Motive, Refused, NotAtWithheld)]
    [InlineData(0, new[] { 2 }, 2, Reason, Motive, OutOfOrder, NotReached)]
    [InlineData(1, new[] { 3 }, 3, Reason, Motive, OutOfOrder, NotReached)]
    [InlineData(1, new[] { 2 }, 2, Reason, "review_found_personal_data", Refused, NotAtWithheld)]
    [InlineData(1, new[] { 2 }, 2, "review_found", Motive, Refused, NotItsEvent)]
    [InlineData(1, new[] { 2 }, 2, "review_refused", Motive, Refused, NotItsEvent)]
    public Task TheRefusalAnywhereButThereOrWithAnotherMotiveOrReasonIsRefusedAndTheBatchStaysOpen(
        int marked, int[] withheld, int place, string reason, string motive, string code, string message)
    {
        ArgumentNullException.ThrowIfNull(withheld);
        return RefusalRefusedAsync(marked, withheld, place, reason, motive, code, message);
    }

    private static async Task RefusalRefusedAsync(int marked, int[] withheld, int place, string reason, string motive, string code, string message)
    {
        await using var world = await GuardWorldAsync();
        var batch = await DrawnAsync(world, marked, withheld);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RefuseAsync(world, batch, place, (reason, motive)));

        Assert.Equal(
            (code, message, "open,-"),
            (refused.SqlState, refused.MessageText, (string)(await world.OwnerInDomainAsync(IngestionWorld.Domain, State, ("id", batch)))!));
    }

    [DatabaseFact]
    public async Task ARefusalWhoseMotiveIsNotANameOfTheChainIsRefusedByTheShapeOfItsEventAndTheBatchStaysOpen()
    {
        await using var world = await GuardWorldAsync();
        var batch = await DrawnAsync(world, 1, [2]);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RefuseAsync(world, batch, 2, (Reason, "Sample_Item_Withheld")));

        Assert.Equal(
            ("23514", "custody_event_batch_shape", "open,-"),
            (refused.SqlState, refused.ConstraintName, (string)(await world.OwnerInDomainAsync(IngestionWorld.Domain, State, ("id", batch)))!));
    }

    private static Task<object?> RefuseAsync(ContentWorld world, long batch, int place, (string Reason, string Motive) refusal) =>
        world.InDomainAfterAsync(
            ReviewEvents, IngestionWorld.Domain, Review, ("id", batch), ("person", IngestionWorld.Person), ("reason", refusal.Reason), ("finding", Finding),
            ("motive", refusal.Motive), ("place", place));

    private static async Task<ContentWorld> GuardWorldAsync()
    {
        var world = await IngestionWorld.CreateAsync();
        Assert.Equal(ItemTexts.ClearanceTriggersAlways, await world.ScalarAsync(ItemTexts.ClearanceTriggers));
        Assert.Equal("A", await world.ScalarAsync(ItemTexts.BatchChangeTrigger));
        return world;
    }

    /// <summary>A batch of three pseudonymized items drawn whole, its places up to <paramref name="marked"/> marked and then the items at <paramref name="withheld"/> withheld.</summary>
    private static async Task<long> DrawnAsync(ContentWorld world, int marked, int[] withheld)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        for (var item = 0; item < 3; item++)
        {
            _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        }

        Assert.Equal(BatchReviewOutcome.Drawn, (await new BatchReviews(world.DataSource, 3).DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), Token)).Outcome);
        for (var mark = 1; mark <= marked; mark++)
        {
            Assert.Equal(BatchReviewOutcome.Marked, (await new SampleMarks(world.DataSource).MarkAsync(new BatchMarking(IngestionWorld.Domain, batch, IngestionWorld.Person, mark), Token)).Outcome);
        }

        Assert.Equal(0L, await WithheldAsync(world, batch));
        foreach (var place in withheld)
        {
            _ = await world.AsSuperuserAsync(WithholdAt, ("id", batch), ("place", place));
        }

        Assert.Equal(withheld.Length, await WithheldAsync(world, batch));
        return batch;
    }

    /// <summary>How many items of the batch are withheld, read as the superuser under the domain, since the owner does not see the items of an open batch.</summary>
    private static async Task<long> WithheldAsync(ContentWorld world, long batch) =>
        (long)(await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, ItemTexts.WithheldItems, ("batch", batch)))!;
}
