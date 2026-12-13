using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The clearance of an item for the version of the sanitizer it holds: the system writes it with the text, any change of the text or of the version takes it away and a write of the
/// map alone does not, the database takes
/// it only in the transaction that writes the text and for the version written, and an item without it is withheld: its sanitized text is not read, and a batch whose sample holds it is
/// neither accepted nor stopped at it with a finding or a refusal. Every test checks first that the triggers that hold this fire always, and turns none off.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemClearanceTests
{
    private const string Refused = "CE005";
    private const string NotItsWrite = "an item is cleared for the version it holds, in the transaction that writes its text";
    private const string AtWithheld = "a batch is accepted only with no item of its sample withheld, and a review stops at a withheld item neither with a finding nor with a refusal";
    private const string OtherVersion = "0000000000000000000000000000000000000000000000000000000000000000";
    private const string ClearedVersion = "SELECT version FROM content.item_cleared WHERE item_id = @id";
    private const string BatchOfItem = "SELECT batch_id FROM content.item_text WHERE id = @id";
    private const string Clear = "INSERT INTO content.item_cleared (domain_id, item_id, version) VALUES (@domain, @id, @version) RETURNING version";
    private const string Touch = "UPDATE content.item_text SET sanitized_text = sanitized_text WHERE id = @id";

    /// <summary>Writes the map of the item again in the statement that writes its text, as the writing paths do: the pseudonymized text holds only with a map written in its transaction.</summary>
    private const string WithItsMap = "WITH map AS (UPDATE content.reversal_map SET entries = entries WHERE item_id = @id)";

    private const string WriteMap = "UPDATE content.reversal_map SET entries = entries WHERE item_id = @id";
    private const string RawItem = "INSERT INTO content.item_text (domain_id, batch_id, raw_text, dek_epoch, dek_wrapped) VALUES (@domain, @batch, decode('a1', 'hex'), 1, decode('c3', 'hex'))";
    private const string ClearWritten =
        "INSERT INTO content.item_cleared (domain_id, item_id, version) SELECT domain_id, id, @version FROM content.item_text "
        + "WHERE xmin = pg_catalog.pg_current_xact_id()::pg_catalog.xid RETURNING version";

    private const string AcceptEvents =
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'ingestion_batch', @id, 'batch_pseudonymized', 'administrative_act'); "
        + "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'ingestion_batch', @id, 'batch_closed', 'batch_accepted')";

    private const string Accept = "UPDATE content.ingestion_batch SET state = 'accepted' WHERE id = @id RETURNING state";

    private const string ReviewEvents =
        "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (@person, 'ingestion_batch', @id, 'batch_reviewed', @reason); "
        + "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) VALUES (@person, 'ingestion_batch', @id, 'batch_closed', 'batch_rejected', @motive)";

    private const string Review =
        "UPDATE content.ingestion_batch SET reviewed_by = @person, review_finding = @finding, finding_position = 1, state = 'rejected', motive = @motive WHERE id = @id RETURNING state";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AnItemWrittenByTheSystemIsClearedForTheVersionItHoldsAndItsSanitizedTextIsRead()
    {
        await using var world = await ClearanceWorldAsync();
        var item = await AcceptedItemAsync(world);

        var read = await ReadSanitizedAsync(world, item);

        Assert.Equal(
            (ItemTexts.Version, ContentReadOutcome.Read, PseudonymizedTexts.Sanitized),
            (await world.OwnerInDomainAsync(IngestionWorld.Domain, ClearedVersion, ("id", item)), read.Outcome, read.Text));
    }

    [DatabaseTheory]
    [InlineData("sanitized_text")]
    [InlineData("pseudonymized_text")]
    [InlineData("sanitization_version")]
    [InlineData("sanitization_trail")]
    public async Task AnyWriteOfTheTextOrOfTheVersionTakesTheClearanceAwayAndTheTextIsWithheld(string column)
    {
        await using var world = await ClearanceWorldAsync();
        var item = await AcceptedItemAsync(world);
        Assert.Equal(ItemTexts.Version, await world.OwnerInDomainAsync(IngestionWorld.Domain, ClearedVersion, ("id", item)));

        var written = await world.AsSuperuserAsync($"{WithItsMap} UPDATE content.item_text SET {column} = {column} WHERE id = @id", ("id", item));
        var read = await ReadSanitizedAsync(world, item);

        Assert.Equal(
            (1, null, ContentReadOutcome.Withheld, null, 0L),
            (written, await world.OwnerInDomainAsync(IngestionWorld.Domain, ClearedVersion, ("id", item)), read.Outcome, read.Text,
                await world.ScalarAsync("SELECT count(*) FROM public.custody_event WHERE step = 'sanitized_text_read'")));
    }

    [DatabaseFact]
    public async Task AWriteOfTheMapAloneLeavesTheClearance()
    {
        await using var world = await ClearanceWorldAsync();
        var item = await AcceptedItemAsync(world);

        var written = await world.AsSuperuserAsync(WriteMap, ("id", item));
        var read = await ReadSanitizedAsync(world, item);

        Assert.Equal(
            (1, ItemTexts.Version, ContentReadOutcome.Read, PseudonymizedTexts.Sanitized),
            (written, await world.OwnerInDomainAsync(IngestionWorld.Domain, ClearedVersion, ("id", item)), read.Outcome, read.Text));
    }

    [DatabaseFact]
    public async Task TheClearanceIsTakenOnlyInTheTransactionThatWritesTheTextAndForTheVersionWritten()
    {
        await using var world = await ClearanceWorldAsync();
        var item = await AcceptedItemAsync(world);
        _ = await world.AsSuperuserAsync(Touch, ("id", item));
        var batch = (long)(await world.OwnerInDomainAsync(IngestionWorld.Domain, BatchOfItem, ("id", item)))!;
        Assert.Equal(1L, await WithheldAsync(world, batch));
        (string, object)[] clearing = [("domain", IngestionWorld.Domain), ("id", item), ("version", ItemTexts.Version)];
        (string, object)[] otherVersion = [("domain", IngestionWorld.Domain), ("id", item), ("version", OtherVersion)];

        var outside = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(IngestionWorld.Domain, Clear, clearing));
        var wrong = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(Touch, IngestionWorld.Domain, Clear, otherVersion));
        var withItsWrite = await world.InDomainAfterAsync(Touch, IngestionWorld.Domain, Clear, clearing);

        Assert.Equal(
            ((Refused, NotItsWrite), (Refused, NotItsWrite), ItemTexts.Version),
            ((outside.SqlState, outside.MessageText), (wrong.SqlState, wrong.MessageText), withItsWrite));
    }

    [DatabaseFact]
    public async Task NoClearanceHoldsWithoutAVersion()
    {
        await using var world = await ClearanceWorldAsync();
        var item = await AcceptedItemAsync(world);
        _ = await world.AsSuperuserAsync(Touch, ("id", item));
        var batch = await IngestionWorld.OpenAsync(world);

        // The superuser declares no domain, so only the column stands; the item written with no version is refused in its own write.
        var noVersion = await Assert.ThrowsAsync<PostgresException>(
            () => world.AsSuperuserAsync("INSERT INTO content.item_cleared (domain_id, item_id, version) VALUES (@domain, @id, NULL)", ("domain", IngestionWorld.Domain), ("id", item)));
        var unsanitized = await Assert.ThrowsAsync<PostgresException>(
            () => world.InDomainAfterAsync(RawItem, IngestionWorld.Domain, ClearWritten, ("domain", IngestionWorld.Domain), ("batch", batch), ("version", ItemTexts.Version)));

        Assert.Equal((PostgresErrorCodes.NotNullViolation, Refused, NotItsWrite), (noVersion.SqlState, unsanitized.SqlState, unsanitized.MessageText));
    }

    [DatabaseFact]
    public async Task ABatchWhoseSampleHoldsAWithheldItemIsNotAccepted()
    {
        await using var world = await ClearanceWorldAsync();
        var batch = await ReviewedCleanAsync(world);
        var cleared = await ReviewedCleanAsync(world);
        Assert.Equal((0L, 0L), (await WithheldAsync(world, batch), await WithheldAsync(world, cleared)));
        _ = await world.AsSuperuserAsync("UPDATE content.item_text SET sanitized_text = sanitized_text WHERE batch_id = @id", ("id", batch));
        Assert.Equal((1L, 0L), (await WithheldAsync(world, batch), await WithheldAsync(world, cleared)));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(AcceptEvents, IngestionWorld.Domain, Accept, ("id", batch)));
        var accepted = await world.InDomainAfterAsync(AcceptEvents, IngestionWorld.Domain, Accept, ("id", cleared));

        Assert.Equal((Refused, AtWithheld, "accepted"), (refused.SqlState, refused.MessageText, accepted));
    }

    [DatabaseTheory]
    [InlineData(true, "review_found", "contact_not_treated", "review_found_personal_data")]
    [InlineData(false, "review_refused", "sem_pseudonimizado", "sample_item_not_pseudonymized")]
    public async Task AReviewDoesNotStopAtAWithheldItemWithAFindingOrARefusal(bool pseudonymized, string reason, string finding, string motive)
    {
        await using var world = await ClearanceWorldAsync();
        var (batch, item) = await DrawnAsync(world, pseudonymized);
        _ = await world.AsSuperuserAsync(Touch, ("id", item));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReviewAsync(world, batch, (reason, finding, motive)));

        Assert.Equal((Refused, AtWithheld), (refused.SqlState, refused.MessageText));
    }

    [DatabaseTheory]
    [InlineData(true, "review_found", "contact_not_treated", "review_found_personal_data")]
    [InlineData(false, "review_refused", "sem_pseudonimizado", "sample_item_not_pseudonymized")]
    public async Task AReviewStopsWithAFindingOrARefusalAtTheSameItemCleared(bool pseudonymized, string reason, string finding, string motive)
    {
        await using var world = await ClearanceWorldAsync();
        var (batch, _) = await DrawnAsync(world, pseudonymized);

        Assert.Equal("rejected", await ReviewAsync(world, batch, (reason, finding, motive)));
    }

    /// <summary>How many items of the batch are withheld, read as the superuser under the domain, since the owner does not see the items of an open batch.</summary>
    private static async Task<long> WithheldAsync(ContentWorld world, long batch) =>
        (long)(await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, ItemTexts.WithheldItems, ("batch", batch)))!;

    /// <summary>The world of the batches, after checking that each trigger that holds the clearance fires for every role.</summary>
    private static async Task<ContentWorld> ClearanceWorldAsync()
    {
        var world = await IngestionWorld.CreateAsync();
        Assert.Equal(ItemTexts.ClearanceTriggersAlways, await world.ScalarAsync(ItemTexts.ClearanceTriggers));
        return world;
    }

    /// <summary>An item written by the system with its pseudonymized text, in a batch accepted after a clean review, which the application sees outside the transaction that wrote it.</summary>
    private static async Task<long> AcceptedItemAsync(ContentWorld world)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        var item = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        Assert.Equal(BatchOutcome.Accepted, (await IngestionWorld.AcceptAsync(world, batch)).Outcome);
        return item;
    }

    /// <summary>A batch of one item, with the pseudonymized text or only the sanitized one, drawn and not marked.</summary>
    private static async Task<(long Batch, long Item)> DrawnAsync(ContentWorld world, bool pseudonymized)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        var item = pseudonymized ? await IngestionWorld.AddPseudonymizedItemAsync(world, batch) : await IngestionWorld.AddItemAsync(world, batch);
        Assert.Equal(BatchReviewOutcome.Drawn, (await new BatchReviews(world.DataSource, 1).DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), Token)).Outcome);
        return (batch, item);
    }

    /// <summary>A batch of one item with the pseudonymized text, drawn, its place marked, and reviewed with nothing found, as the review that does not accept leaves it.</summary>
    private static async Task<long> ReviewedCleanAsync(ContentWorld world)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        var reviews = new BatchReviews(world.DataSource, 1);
        Assert.Equal(BatchReviewOutcome.Drawn, (await reviews.DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), Token)).Outcome);
        Assert.Equal(BatchReviewOutcome.Marked, (await new SampleMarks(world.DataSource).MarkAsync(new BatchMarking(IngestionWorld.Domain, batch, IngestionWorld.Person, 1), Token)).Outcome);
        Assert.Equal(BatchReviewOutcome.Reviewed, (await reviews.ReviewAsync(new BatchReviewing(IngestionWorld.Domain, batch, IngestionWorld.Person), Token)).Outcome);
        return batch;
    }

    private static Task<object?> ReviewAsync(ContentWorld world, long batch, (string Reason, string Finding, string Motive) review) =>
        world.InDomainAfterAsync(
            ReviewEvents, IngestionWorld.Domain, Review, ("id", batch), ("person", IngestionWorld.Person), ("reason", review.Reason), ("finding", review.Finding), ("motive", review.Motive));

    private static Task<ContentReadResult> ReadSanitizedAsync(ContentWorld world, long item) =>
        world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.SanitizedText, IngestionWorld.Domain, item), Token);
}
