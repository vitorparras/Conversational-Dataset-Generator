using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// A batch whose submission did not end, which holds part of the material: neither the review nor the database samples or accepts it, whoever writes, and it can still be rejected,
/// also when it was sampled or reviewed before this was refused. The end of a submission is its event in the chain, which only an open batch takes.
/// </summary>
[Trait("Category", "Database")]
public sealed class UnfinishedSubmissionTests
{
    private const string Refused = "a batch is sampled and accepted only after its submission ended";

    private const string State = "SELECT state || ',' || coalesce(motive, '-') || ',' || coalesce(review_sample, '-') FROM content.ingestion_batch WHERE id = @id";

    private const string Items = "SELECT count(*) FROM content.item_text WHERE batch_id = @id AND emptied_at IS NULL";

    private const string Ended = "SELECT count(*) FROM public.custody_event WHERE item_kind = 'ingestion_batch' AND item_id = @id AND step = 'batch_sanitized'";

    private const string Closings = "SELECT count(*) FROM public.custody_event WHERE item_kind = 'ingestion_batch' AND item_id = @id AND step = 'batch_closed'";

    /// <summary>The draw as a statement of its own, with the event the database asks of it.</summary>
    private const string Draw =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (1, 'ingestion_batch', @id, 'batch_sampled', 'administrative_act'); "
        + "UPDATE content.ingestion_batch SET review_sample = '1' WHERE id = @id";

    /// <summary>The acceptance as a statement of its own, with the events the database asks of it.</summary>
    private const string Accept =
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'ingestion_batch', @id, 'batch_pseudonymized', 'administrative_act'); "
        + "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'ingestion_batch', @id, 'batch_closed', 'batch_accepted'); "
        + "UPDATE content.ingestion_batch SET state = 'accepted' WHERE id = @id";

    /// <summary>The batch sampled whole with every place marked, as it could be before the refusal; the triggers are set aside, since no path writes it any more.</summary>
    private const string SampledBefore =
        "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; "
        + "UPDATE content.ingestion_batch SET review_sample = (SELECT string_agg(id::text, ',' ORDER BY id) FROM content.item_text WHERE batch_id = @id), sampled_at = now(), "
        + "reviewed_position = 2 WHERE id = @id; ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER";

    /// <summary>The batch of <see cref="SampledBefore" /> with its review done and nothing found.</summary>
    private const string ReviewedBefore =
        "ALTER TABLE content.ingestion_batch DISABLE TRIGGER USER; UPDATE content.ingestion_batch SET reviewed_by = 1, reviewed_at = now() WHERE id = @id; "
        + "ALTER TABLE content.ingestion_batch ENABLE TRIGGER USER";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task NoSampleIsDrawnBeforeTheSubmissionEndsAndOneIsDrawnAfter()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await PartialAsync(world, 'a');
        var other = await PartialAsync(world, 'b');
        await ReviewedBatches.EndSubmissionAsync(world.DataSource, IngestionWorld.Domain, other, IngestionWorld.Person);

        var before = await DrawAsync(world, batch);
        var byStatement = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(IngestionWorld.Domain, Draw, ("id", batch)));
        var held = await world.AsSuperuserAsync(State, ("id", batch));
        await ReviewedBatches.EndSubmissionAsync(world.DataSource, IngestionWorld.Domain, batch, IngestionWorld.Person);
        var after = await DrawAsync(world, batch);

        Assert.Equal((BatchReviewOutcome.Unfinished, BatchReviewOutcome.Drawn), (before.Outcome, after.Outcome));
        Assert.Equal(("CE005", Refused, "open,-,-"), (byStatement.SqlState, byStatement.MessageText, (string)held!));
    }

    [DatabaseFact]
    public async Task ABatchSampledBeforeTheRefusalIsNeitherApprovedNorAcceptedAndCanBeRejected()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await PartialAsync(world, 'a');
        _ = await world.AsSuperuserAsync(SampledBefore, ("id", batch));

        var approved = await new BatchApprovals(world.DataSource).ApproveAsync(new BatchApproval(IngestionWorld.Domain, batch, IngestionWorld.Person), Token);
        _ = await world.AsSuperuserAsync(ReviewedBefore, ("id", batch));
        var accepted = await IngestionWorld.BatchesOf(world).AcceptAsync(Closing(batch), Token);
        var byStatement = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(IngestionWorld.Domain, Accept, ("id", batch)));
        var rejected = await RejectAsync(world, batch);

        Assert.Equal((BatchReviewOutcome.Unfinished, BatchOutcome.Unfinished, BatchOutcome.Rejected), (approved.Outcome, accepted.Outcome, rejected.Outcome));
        Assert.Equal(("CE005", Refused), (byStatement.SqlState, byStatement.MessageText));
        Assert.Equal(0L, await world.AsSuperuserAsync(Items, ("id", batch)));
    }

    [DatabaseFact]
    public async Task ABatchWithNoSubmissionRecordedIsSampledAndAcceptedWithoutTheEvent()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);

        var accepted = await IngestionWorld.AcceptAsync(world, batch);

        Assert.Equal((BatchOutcome.Accepted, 0L), (accepted.Outcome, (long)(await world.AsSuperuserAsync(Ended, ("id", batch)))!));
    }

    [DatabaseFact]
    public async Task ABatchRejectedInTheMiddleOfItsSubmissionTakesNoItemAndNoEndAndKeepsNothing()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await PartialAsync(world, 'a');

        var rejected = await RejectAsync(world, batch);
        _ = await Assert.ThrowsAsync<PostgresException>(() => IngestionWorld.AddPseudonymizedItemAsync(world, batch));
        var ended = await IngestionWorld.BatchesOf(world).SanitizedAsync(Closing(batch), new string('a', 64), Token);

        Assert.Equal((BatchOutcome.Rejected, null), (rejected.Outcome, ended));
        Assert.Equal((0L, 0L), ((long)(await world.AsSuperuserAsync(Items, ("id", batch)))!, (long)(await world.AsSuperuserAsync(Ended, ("id", batch)))!));
    }

    [DatabaseFact]
    public async Task ABatchWhoseSubmissionEndedIsNotRejectedAsInterruptedAndKeepsItsItems()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await PartialAsync(world, 'a');
        await ReviewedBatches.EndSubmissionAsync(world.DataSource, IngestionWorld.Domain, batch, IngestionWorld.Person);

        var refused = await RejectAsync(world, batch);
        var held = ((string)(await world.AsSuperuserAsync(State, ("id", batch)))!, (long)(await world.AsSuperuserAsync(Items, ("id", batch)))!);
        var closings = await world.AsSuperuserAsync(Closings, ("id", batch));
        var otherwise = await IngestionWorld.BatchesOf(world).RejectAsync(Closing(batch), "zqx_motive", Token);

        Assert.Equal((BatchOutcome.SubmissionEnded, BatchOutcome.Rejected), (refused.Outcome, otherwise.Outcome));
        Assert.Equal((("open,-,-", 2L), 0L), (held, (long)closings!));
    }

    [DatabaseFact]
    public async Task TheRefusalHoldsWhoeverWrites()
    {
        await using var world = await IngestionWorld.CreateAsync();

        Assert.Equal(
            "A",
            await world.ScalarAsync(
                "SELECT tgenabled::text FROM pg_catalog.pg_trigger WHERE tgname = 'batch_waits_for_its_submission' AND tgrelid = 'content.ingestion_batch'::regclass"));
    }

    /// <summary>A batch opened by a submission that wrote two items and stopped there.</summary>
    private static async Task<long> PartialAsync(BatchesWorld world, char digit)
    {
        var batch = await IngestionWorld.OpenFileAsync(world, IngestionWorld.Domain, digit);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        return batch;
    }

    private static Task<BatchReviewResult> DrawAsync(BatchesWorld world, long batch) =>
        new BatchReviews(world.DataSource, 2).DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), Token);

    private static Task<BatchResult> RejectAsync(BatchesWorld world, long batch) =>
        IngestionWorld.BatchesOf(world).RejectAsync(Closing(batch), BatchMotives.SubmissionInterrupted, Token);

    private static BatchClosing Closing(long batch) => new(IngestionWorld.Domain, batch, CustodyAuthor.Person(IngestionWorld.Person));
}
