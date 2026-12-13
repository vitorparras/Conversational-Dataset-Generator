using Core.Persistence.Content;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The refusal of the review at a withheld item of the sample: the review neither reads nor passes an item not cleared for the version it holds, so the person who reviews rejects the
/// whole batch with its material, with a reason of the chain and a motive of their own that tell neither personal data found nor an item without the text. It holds only at the first
/// withheld item of the sample, at a place the review reached; a finding or the refusal of an item without the text at a withheld item is answered as withheld and writes nothing. No
/// text is read, and every test checks first that the triggers holding the clearance fire for every role, builds the withheld item by a write of its text, shows it withheld, and turns
/// nothing off.
/// </summary>
[Trait("Category", "Database")]
public sealed class WithheldRefusalsTests
{
    private const string Motive = "sample_item_withheld";
    private const string TheRefusal = "batch_reviewed:review_withheld:-,batch_closed:batch_rejected:" + Motive;
    private const string State = "SELECT state || ',' || coalesce(motive, '-') FROM content.ingestion_batch WHERE id = @id";
    private const string Written = "SELECT count(*) FROM public.custody_event";
    private const string Reads = "SELECT count(*) FROM public.custody_event WHERE step IN ('sanitized_text_read', 'pseudonymized_text_read')";

    /// <summary>What is left of the material of the batch: items, maps, markers of the items, occurrences and marks.</summary>
    private const string Material =
        "SELECT (SELECT count(*) FROM content.item_text WHERE batch_id = @id) || ',' || (SELECT count(*) FROM content.reversal_map WHERE batch_id = @id) || ',' "
        + "|| (SELECT count(*) FROM content.item_marker m JOIN content.item_text i ON i.id = m.item_id WHERE i.batch_id = @id) || ',' "
        + "|| (SELECT count(*) FROM content.replication_occurrence WHERE batch_id = @id) || ',' || (SELECT count(*) FROM content.replication_mark WHERE batch_id = @id)";

    /// <summary>Writes the text of the item at one place of the sample again, as it is: the write takes its clearance away, and the item is withheld.</summary>
    private const string WithholdAt =
        "UPDATE content.item_text SET sanitized_text = sanitized_text "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ARefusalAtTheWithheldItemOfTheTurnRejectsTheBatchWithItsOwnReasonAndMotiveReadsNoTextAndLeavesNoMaterial()
    {
        await using var world = await RefusalWorldAsync();
        var batch = await DrawnAsync(world, marked: 1, withheld: [2]);

        var refused = await RefuseAsync(world, batch, 2);
        var read = await new BatchReviews(world.DataSource, 3).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, batch, Token);
        var events = (string)(await world.ScalarAsync(IngestionWorld.Events))!;
        var verified = await new CustodyVerifier(world.DataSource, TimeProvider.System).VerifyAsync(Token);

        Assert.Equal(BatchReviewOutcome.Rejected, refused.Outcome);
        Assert.Equal(
            (BatchState.Rejected, IngestionWorld.Person, SampleRefusals.WithheldFinding, 2, true),
            (read!.State, read.ReviewerId, read.Finding, read.FindingPosition, read.ReviewedAt is not null));
        Assert.EndsWith(TheRefusal, events, StringComparison.Ordinal);
        Assert.DoesNotContain("review_found", events, StringComparison.Ordinal);
        Assert.DoesNotContain("review_refused", events, StringComparison.Ordinal);
        Assert.Equal(
            ($"rejected,{Motive}", "0,0,0,0,0", 0L),
            ((string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (string)(await world.AsSuperuserAsync(Material, ("id", batch)))!, (long)(await world.ScalarAsync(Reads))!));
        Assert.True(verified.Passed);
    }

    [DatabaseFact]
    public async Task ARefusalAtTheWithheldItemOfASampleMarkedWholeBeforeTheItemWasWithheldRejectsTheBatch()
    {
        await using var world = await RefusalWorldAsync();
        var batch = await DrawnAsync(world, marked: 3, withheld: [2]);

        var refused = await RefuseAsync(world, batch, 2);

        Assert.Equal((BatchReviewOutcome.Rejected, $"rejected,{Motive}"), (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!));
    }

    [DatabaseTheory]
    [InlineData(0, new int[0], 1)]
    [InlineData(1, new[] { 2 }, 1)]
    [InlineData(0, new[] { 2 }, 2)]
    [InlineData(3, new[] { 1, 3 }, 3)]
    [InlineData(3, new[] { 3 }, 1)]
    public Task ARefusalAnywhereButAtTheFirstWithheldItemTheReviewReachedIsAnsweredAsNotWithheldAndWritesNothing(int marked, int[] withheld, int place)
    {
        ArgumentNullException.ThrowIfNull(withheld);
        return NotWithheldAsync(marked, withheld, place);
    }

    private static async Task NotWithheldAsync(int marked, int[] withheld, int place)
    {
        await using var world = await RefusalWorldAsync();
        var batch = await DrawnAsync(world, marked, withheld);
        var written = (long)(await world.ScalarAsync(Written))!;

        var refused = await RefuseAsync(world, batch, place);

        Assert.Equal(
            (BatchReviewOutcome.NotWithheld, "open,-", written),
            (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (long)(await world.ScalarAsync(Written))!));
    }

    [DatabaseTheory]
    [InlineData(0, new int[0], 1)]
    [InlineData(1, new[] { 2 }, 1)]
    [InlineData(0, new[] { 2 }, 2)]
    [InlineData(3, new[] { 1, 3 }, 3)]
    [InlineData(3, new[] { 3 }, 1)]
    public Task TheStatementOfTheRefusalItselfChangesNoBatchAnywhereButAtTheFirstWithheldItemTheReviewReached(int marked, int[] withheld, int place)
    {
        ArgumentNullException.ThrowIfNull(withheld);
        return StatementChangesNoneAsync(marked, withheld, place);
    }

    private static async Task StatementChangesNoneAsync(int marked, int[] withheld, int place)
    {
        await using var world = await RefusalWorldAsync();
        var batch = await DrawnAsync(world, marked, withheld);
        var statement = $"WITH changed AS ({ContentQueries.CloseBatchReviewWithheld} RETURNING id) SELECT count(*) FROM changed";
        object? changed = null;

        // A guard of the database that refuses the statement shows it let the batch through: the statement alone has to change none, with no refusal.
        var refused = await Record.ExceptionAsync(async () => changed = await world.InDomainAsync(
            IngestionWorld.Domain, statement, ("id", batch), ("reviewer", IngestionWorld.Person), ("finding", SampleRefusals.WithheldFinding), ("place", place), ("motive", Motive)));

        Assert.Equal(
            (null, 0L, "open,-"),
            ((refused as PostgresException)?.SqlState ?? refused?.GetType().Name, (long?)changed, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!));
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFindingOrTheRefusalOfAnItemWithoutTheTextAtAWithheldItemIsAnsweredAsWithheldAndWritesNothing(bool finding)
    {
        await using var world = await RefusalWorldAsync();
        var batch = await DrawnAsync(world, marked: 1, withheld: [2]);
        var written = (long)(await world.ScalarAsync(Written))!;

        var refused = finding
            ? await new BatchReviews(world.DataSource, 3).ReviewAsync(new BatchReviewing(IngestionWorld.Domain, batch, IngestionWorld.Person, "contact_not_treated", 2), Token)
            : await new SampleRefusals(world.DataSource).RefuseAsync(new BatchRefusing(IngestionWorld.Domain, batch, IngestionWorld.Person, 2), Token);

        Assert.Equal(
            (BatchReviewOutcome.Withheld, "open,-", written),
            (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (long)(await world.ScalarAsync(Written))!));
    }

    [DatabaseFact]
    public async Task TheReviewDoesNotTakeTheWordOfThisRefusalAsAFindingOfPersonalData()
    {
        await using var world = await RefusalWorldAsync();
        var batch = await DrawnAsync(world, marked: 1, withheld: [2]);

        var refused = await new BatchReviews(world.DataSource, 3).ReviewAsync(
            new BatchReviewing(IngestionWorld.Domain, batch, IngestionWorld.Person, SampleRefusals.WithheldFinding, 2), Token);

        Assert.Equal((BatchReviewOutcome.FindingRefused, "open,-"), (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!));
    }

    private static Task<BatchReviewResult> RefuseAsync(BatchesWorld world, long batch, int place) =>
        new SampleRefusals(world.DataSource).RefuseWithheldAsync(new BatchRefusing(IngestionWorld.Domain, batch, IngestionWorld.Person, place), Token);

    private static async Task<BatchesWorld> RefusalWorldAsync()
    {
        var world = await IngestionWorld.CreateAsync();
        Assert.Equal(ItemTexts.ClearanceTriggersAlways, (string?)await world.AsSuperuserAsync(ItemTexts.ClearanceTriggers));
        Assert.Equal("A", (string?)await world.AsSuperuserAsync(ItemTexts.BatchChangeTrigger));
        return world;
    }

    /// <summary>
    /// The batch with three pseudonymized items, drawn whole, the places up to <paramref name="marked"/> marked and then the items at the places <paramref name="withheld"/> withheld,
    /// shown withheld and the only ones.
    /// </summary>
    private static async Task<long> DrawnAsync(BatchesWorld world, int marked, int[] withheld)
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

        foreach (var place in withheld)
        {
            _ = await world.AsSuperuserAsync(WithholdAt, ("id", batch), ("place", place));
        }

        Assert.Equal(withheld.Length, (long)(await world.AsSuperuserAsync(ItemTexts.WithheldItems, ("batch", batch)))!);
        return batch;
    }
}
