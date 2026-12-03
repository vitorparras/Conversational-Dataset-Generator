using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The database accepts a batch only when the review marked every place of the sample and every item of it has the pseudonymized text (issue 946): the statement of the acceptance itself,
/// with the events it needs, is refused when either half is missing, and an item emptied since the draw is no text to show and does not hold the acceptance back.
/// </summary>
[Trait("Category", "Database")]
public sealed class AcceptanceGuardTests
{
    private const string WithoutEvent = "CE005";
    private const string Guard = "a batch is accepted only after every place of its sample was marked and with the pseudonymized text of every item of it";

    private const string ReviewGuard = "a batch is accepted only after the review of its sample, and the review found nothing";

    private const string Events =
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'ingestion_batch', @id, 'batch_pseudonymized', 'administrative_act'); "
        + "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'ingestion_batch', @id, 'batch_closed', 'batch_accepted')";

    private const string Accept = "UPDATE content.ingestion_batch SET state = 'accepted' WHERE id = @id RETURNING state";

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
    public async Task EveryPlaceMarkedAndEveryItemWithTheTextIsAccepted()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await ReviewedAsync(world, marked: 3);

        var state = await world.InDomainAfterAsync(Events, IngestionWorld.Domain, Accept, ("id", batch));

        Assert.Equal("accepted", state);
    }

    [DatabaseFact]
    public async Task EveryPlaceMarkedWithAnItemThatLostTheTextIsRefused()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await ReviewedAsync(world, marked: 3);
        Assert.Equal(1, await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", 2)));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(Events, IngestionWorld.Domain, Accept, ("id", batch)));

        Assert.Equal((WithoutEvent, Guard), (refused.SqlState, refused.MessageText));
    }

    [DatabaseFact]
    public async Task EveryItemWithTheTextAndAPlaceNotMarkedIsRefused()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await ReviewedAsync(world, marked: 2);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(Events, IngestionWorld.Domain, Accept, ("id", batch)));

        Assert.Equal((WithoutEvent, Guard), (refused.SqlState, refused.MessageText));
    }

    [DatabaseFact]
    public async Task NoPlaceMarkedIsRefusedEvenWithEveryItemWithTheText()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await ReviewedAsync(world, marked: 0);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(Events, IngestionWorld.Domain, Accept, ("id", batch)));

        Assert.Equal((WithoutEvent, Guard), (refused.SqlState, refused.MessageText));
    }

    [DatabaseFact]
    public async Task ASampleNeitherReviewedNorMarkedIsRefusedForTheReviewFirst()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAfterAsync(Events, IngestionWorld.Domain, Accept, ("id", batch)));

        Assert.Equal((WithoutEvent, ReviewGuard), (refused.SqlState, refused.MessageText));
    }

    [DatabaseFact]
    public async Task EveryPlaceMarkedAndEveryItemWithTheTextIsRefusedWithoutADeclaredDomain()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await ReviewedAsync(world, marked: 3);

        // The superuser sees every row and declares no domain: only the guard of the acceptance stands between it and an accepted batch.
        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserAsync(Events + "; " + Accept, ("id", batch)));

        Assert.Equal((WithoutEvent, Guard), (refused.SqlState, refused.MessageText));
    }

    [DatabaseFact]
    public async Task AnItemEmptiedSinceTheMarksDoesNotHoldTheAcceptanceBack()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await ReviewedAsync(world, marked: 3);
        Assert.Equal(1, await world.AsSuperuserAsync(EmptyAt, ("id", batch), ("place", 2)));

        var state = await world.InDomainAfterAsync(Events, IngestionWorld.Domain, Accept, ("id", batch));

        Assert.Equal("accepted", state);
    }

    /// <summary>A batch of three items with the text, drawn whole, marked up to the place given and reviewed with nothing found, as the review that does not accept leaves it.</summary>
    private static async Task<long> ReviewedAsync(ContentWorld world, int marked)
    {
        var batch = await DrawnAsync(world);
        var marks = new SampleMarks(world.DataSource);
        for (var place = 1; place <= marked; place++)
        {
            Assert.Equal(BatchReviewOutcome.Marked, (await marks.MarkAsync(new BatchMarking(IngestionWorld.Domain, batch, place), Token)).Outcome);
        }

        var reviewed = await new BatchReviews(world.DataSource, 3).ReviewAsync(new BatchReviewing(IngestionWorld.Domain, batch, IngestionWorld.Person), Token);
        Assert.Equal(BatchReviewOutcome.Reviewed, reviewed.Outcome);
        return batch;
    }

    /// <summary>A batch of three items with the text, drawn whole, with no place marked and no review.</summary>
    private static async Task<long> DrawnAsync(ContentWorld world)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        for (var item = 0; item < 3; item++)
        {
            _ = Assert.NotNull((await world.RealWriter.AddPseudonymizedItemAsync(IngestionWorld.Domain, batch, PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)), Token)).ItemId);
        }

        Assert.Equal(BatchReviewOutcome.Drawn, (await new BatchReviews(world.DataSource, 3).DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), Token)).Outcome);
        return batch;
    }
}
