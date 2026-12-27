using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The refusal of the review at an item of the sample without the pseudonymized text (issue 946): it rejects the whole batch with its material, keeps who refused, the motive and when,
/// with a reason of the chain that tells no personal data found; it holds only at the first item without the text, at a place the review reached; and the same file comes in again.
/// </summary>
[Trait("Category", "Database")]
public sealed class SampleRefusalsTests
{
    private const string Motive = "sample_item_not_pseudonymized";
    private const string TheRefusal = "batch_reviewed:review_refused:-,batch_closed:batch_rejected:" + Motive;
    private const string State = "SELECT state || ',' || coalesce(motive, '-') FROM content.ingestion_batch WHERE id = @id";
    private const string Written = "SELECT count(*) FROM public.custody_event";

    /// <summary>What is left of the material of the batch: items, maps, markers of the items, occurrences and marks.</summary>
    private const string Material =
        "SELECT (SELECT count(*) FROM content.item_text WHERE batch_id = @id) || ',' || (SELECT count(*) FROM content.reversal_map WHERE batch_id = @id) || ',' "
        + "|| (SELECT count(*) FROM content.item_marker m JOIN content.item_text i ON i.id = m.item_id WHERE i.batch_id = @id) || ',' "
        + "|| (SELECT count(*) FROM content.replication_occurrence WHERE batch_id = @id) || ',' || (SELECT count(*) FROM content.replication_mark WHERE batch_id = @id)";

    /// <summary>Takes the pseudonymized text away from the item at one place of the sample, as an item written before the pseudonymization had none.</summary>
    private const string StripAt =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET pseudonymized_text = NULL "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER";

    /// <summary>Empties the item at one place of the sample, with the columns the emptying of the system clears.</summary>
    private const string EmptyAt =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET emptied_at = now(), raw_text = NULL, sanitized_text = NULL, pseudonymized_text = NULL, "
        + "occurrences = NULL, removed_passages = 0, pseudonymized_passages = 0, preserved_passages = 0, sanitization_version = NULL, sanitization_trail = NULL, "
        + "sanitization_counts = NULL, sanitization_untreated = NULL, dek_epoch = NULL, dek_wrapped = NULL "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ARefusalAtTheFirstItemWithoutTheTextRejectsTheBatchKeepsWhoMotiveAndWhenAndLeavesNoMaterial()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: 2, marked: 1);

        var refused = await RefuseAsync(world, batch, 2);
        var read = await new BatchReviews(world.DataSource, 3).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), IngestionWorld.Domain, batch, Token);
        var events = (string)(await world.ScalarAsync(IngestionWorld.Events))!;
        var verified = await new CustodyVerifier(world.DataSource, TimeProvider.System).VerifyAsync(Token);

        Assert.Equal(BatchReviewOutcome.Rejected, refused.Outcome);
        Assert.Equal(
            (BatchState.Rejected, IngestionWorld.Person, "sem_pseudonimizado", 2, true),
            (read!.State, read.ReviewerId, read.Finding, read.FindingPosition, read.ReviewedAt is not null));
        Assert.EndsWith(TheRefusal, events, StringComparison.Ordinal);
        Assert.DoesNotContain("review_found", events, StringComparison.Ordinal);
        Assert.Equal(($"rejected,{Motive}", "0,0,0,0,0"), ((string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (string)(await world.AsSuperuserAsync(Material, ("id", batch)))!));
        Assert.True(verified.Passed);
    }

    [DatabaseFact]
    public async Task ARefusalAtTheFirstPlaceOfTheSampleRejectsTheBatch()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: 1, marked: 0);

        var refused = await RefuseAsync(world, batch, 1);

        Assert.Equal((BatchReviewOutcome.Rejected, $"rejected,{Motive}"), (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!));
    }

    [DatabaseTheory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task ARefusalAnywhereButAtTheFirstItemWithoutTheTextIsRefusedAndWritesNothing(int place)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: 2, marked: 1);
        _ = await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", 3));
        var events = (long)(await world.AsSuperuserAsync(Written))!;

        var refused = await RefuseAsync(world, batch, place);

        Assert.Equal(
            (BatchReviewOutcome.SamplePseudonymized, "open,-", events, "3,3,0,0,0"),
            (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (long)(await world.AsSuperuserAsync(Written))!,
                (string)(await world.AsSuperuserAsync(Material, ("id", batch)))!));
    }

    [DatabaseFact]
    public async Task ARefusalAtTheFirstItemWithoutTheTextBeforeTheReviewReachedItIsRefusedAndWritesNothing()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: 2, marked: 0);
        var events = (long)(await world.AsSuperuserAsync(Written))!;

        var refused = await RefuseAsync(world, batch, 2);

        Assert.Equal(
            (BatchReviewOutcome.SamplePseudonymized, "open,-", events),
            (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (long)(await world.AsSuperuserAsync(Written))!));
    }

    [DatabaseFact]
    public async Task ARefusalAtAReachedItemWithoutTheTextAfterAnotherSuchIsRefusedAndWritesNothing()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: null, marked: 2);
        _ = await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", 2));
        _ = await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", 3));
        var events = (long)(await world.AsSuperuserAsync(Written))!;

        var refused = await RefuseAsync(world, batch, 3);

        Assert.Equal(
            (BatchReviewOutcome.SamplePseudonymized, "open,-", events),
            (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (long)(await world.AsSuperuserAsync(Written))!));
    }

    [DatabaseFact]
    public async Task ARefusalOfABatchNotThereNotDrawnOrReviewedAlreadyIsAnsweredAsSuchAndWritesNothing()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var undrawn = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, undrawn);
        var closed = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: 1, marked: 0);
        Assert.Equal(BatchReviewOutcome.Rejected, (await RefuseAsync(world, closed, 1)).Outcome);
        var reviewed = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: null, marked: 3);
        Assert.Equal(
            BatchReviewOutcome.Reviewed,
            (await new BatchReviews(world.DataSource, 3).ReviewAsync(new BatchReviewing(IngestionWorld.Domain, reviewed, IngestionWorld.Person), Token)).Outcome);
        var events = (long)(await world.AsSuperuserAsync(Written))!;

        var answered = ((await RefuseAsync(world, 999_999, 1)).Outcome, (await RefuseAsync(world, undrawn, 1)).Outcome, (await RefuseAsync(world, closed, 1)).Outcome,
            (await RefuseAsync(world, reviewed, 1)).Outcome);

        Assert.Equal(
            ((BatchReviewOutcome.NotFound, BatchReviewOutcome.NotSampled, BatchReviewOutcome.AlreadyReviewed, BatchReviewOutcome.AlreadyReviewed), events),
            (answered, (long)(await world.AsSuperuserAsync(Written))!));
    }

    [DatabaseFact]
    public async Task AnItemEmptiedSinceTheDrawIsNotRefusedAsWithoutTheText()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: null, marked: 0);
        _ = await world.AsSuperuserAsync(EmptyAt, ("id", batch), ("place", 1));

        var refused = await RefuseAsync(world, batch, 1);

        Assert.Equal((BatchReviewOutcome.SamplePseudonymized, "open,-"), (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!));
    }

    [DatabaseFact]
    public async Task ARefusalByAReviewerWhoIsNotActiveFindsNoBatchAndWritesNothing()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: 2, marked: 1);
        var events = await world.AsSuperuserAsync(Written);
        var material = await world.AsSuperuserAsync(Material, ("id", batch));

        var refused = await new SampleRefusals(world.DataSource).RefuseAsync(new BatchRefusing(IngestionWorld.Domain, batch, await world.PersonAsync("zqx-gone"), 2), Token);

        Assert.Equal((BatchReviewOutcome.NotFound, (CustodyOutcome?)null), (refused.Outcome, refused.Refusal?.Outcome));
        Assert.Equal(
            ("open,-", material, events),
            ((string)(await world.AsSuperuserAsync(State, ("id", batch)))!, await world.AsSuperuserAsync(Material, ("id", batch)), await world.AsSuperuserAsync(Written)));
    }

    [DatabaseFact]
    public async Task TheReviewDoesNotTakeTheWordOfThisRefusalAsAFindingOfPersonalData()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world, await IngestionWorld.OpenAsync(world), strip: 1, marked: 0);

        var refused = await new BatchReviews(world.DataSource, 3).ReviewAsync(
            new BatchReviewing(IngestionWorld.Domain, batch, IngestionWorld.Person, "sem_pseudonimizado", 1), Token);

        Assert.Equal((BatchReviewOutcome.FindingRefused, "open,-"), (refused.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", batch)))!));
    }

    [DatabaseFact]
    public async Task TheSameFileComesInAgainAfterTheRefusalAndIsAccepted()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var first = await DrawnAsync(world, await SubmitAsync(world, 'a'), strip: 1, marked: 0);
        Assert.Equal(BatchReviewOutcome.Rejected, (await RefuseAsync(world, first, 1)).Outcome);

        var again = await DrawnAsync(world, await SubmitAsync(world, 'b'), strip: null, marked: 3);
        var approved = await new BatchApprovals(world.DataSource).ApproveAsync(new BatchApproval(IngestionWorld.Domain, again, IngestionWorld.Person), Token);

        Assert.Equal((BatchReviewOutcome.Approved, "accepted,-"), (approved.Outcome, (string)(await world.AsSuperuserAsync(State, ("id", again)))!));
    }

    /// <summary>Opens a batch for a submission of its own that carries the same file every time: the database takes each submission once, and the file is the digest.</summary>
    private static async Task<long> SubmitAsync(BatchesWorld world, char submission)
    {
        var receipt = new SubmissionReceipt(new string(submission, 32), 10, new string('d', 64));
        var opened = await IngestionWorld.BatchesOf(world).OpenAsync(
            new BatchOpening(IngestionWorld.Domain, IngestionWorld.Person, null, new SubmissionOpening(receipt, OriginDeclaration.Unknown)), Token);
        Assert.Equal(BatchOutcome.Opened, opened.Outcome);
        await ReviewedBatches.EndSubmissionAsync(world.DataSource, IngestionWorld.Domain, opened.BatchId!.Value, IngestionWorld.Person);
        return opened.BatchId.Value;
    }

    private static Task<BatchReviewResult> RefuseAsync(BatchesWorld world, long batch, int place) =>
        new SampleRefusals(world.DataSource).RefuseAsync(new BatchRefusing(IngestionWorld.Domain, batch, IngestionWorld.Person, place), Token);

    /// <summary>The batch with three items with the text, drawn whole, the item at <paramref name="strip"/> without the text and the places up to <paramref name="marked"/> marked.</summary>
    private static async Task<long> DrawnAsync(BatchesWorld world, long batch, int? strip, int marked)
    {
        for (var item = 0; item < 3; item++)
        {
            _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        }

        Assert.Equal(BatchReviewOutcome.Drawn, (await new BatchReviews(world.DataSource, 3).DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), Token)).Outcome);
        if (strip is { } place)
        {
            _ = await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", place));
        }

        for (var mark = 1; mark <= marked; mark++)
        {
            Assert.Equal(BatchReviewOutcome.Marked, (await new SampleMarks(world.DataSource).MarkAsync(new BatchMarking(IngestionWorld.Domain, batch, IngestionWorld.Person, mark), Token)).Outcome);
        }

        return batch;
    }
}
