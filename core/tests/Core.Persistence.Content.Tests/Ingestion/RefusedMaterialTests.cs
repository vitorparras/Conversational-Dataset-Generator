using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>What the refusal at an item without the pseudonymized text leaves of a batch that had one of every kind of material: nothing of any of them.</summary>
[Trait("Category", "Database")]
public sealed class RefusedMaterialTests
{
    /// <summary>What is left of the material of the batch: items, maps, markers of the items, occurrences and marks; the markers are found by the sample, which the batch keeps.</summary>
    private const string Material =
        "SELECT (SELECT count(*) FROM content.item_text WHERE batch_id = @id) || ',' || (SELECT count(*) FROM content.reversal_map WHERE batch_id = @id) || ',' "
        + "|| (SELECT count(*) FROM content.item_marker WHERE item_id = ANY (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])) || ',' "
        + "|| (SELECT count(*) FROM content.replication_occurrence WHERE batch_id = @id) || ',' || (SELECT count(*) FROM content.replication_mark WHERE batch_id = @id)";

    /// <summary>Takes the pseudonymized text away from the first item of the sample, as an item written before the pseudonymization had none.</summary>
    private const string StripFirst =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET pseudonymized_text = NULL "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[1]; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER";

    private static readonly DateTimeOffset Said = new(2031, 5, 6, 9, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ARefusalRemovesTheItemsTheMapsTheMarkersTheOccurrencesAndTheMarks()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        var item = await AddAsync(world, batch);
        _ = await AddAsync(world, batch);
        var occurrence = new StoredOccurrence(item, 0, new string('a', 64), new string('b', 64), 40, Said);
        await new ReplicationStore(world.DataSource).RecordAsync(new ReplicationTarget(IngestionWorld.Domain, batch), [occurrence], [new StoredMark(item, 0, item, 0)], Token);
        Assert.Equal(BatchReviewOutcome.Drawn, (await new BatchReviews(world.DataSource, 3).DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), Token)).Outcome);
        Assert.Equal(1, await world.AsSuperuserAsync(StripFirst, ("id", batch)));
        var before = await MaterialAsync(world, batch);

        var refused = await new SampleRefusals(world.DataSource).RefuseAsync(new BatchRefusing(IngestionWorld.Domain, batch, IngestionWorld.Person, 1), Token);

        Assert.Equal((BatchReviewOutcome.Rejected, "2,2,2,1,1", "0,0,0,0,0"), (refused.Outcome, before, await MaterialAsync(world, batch)));
    }

    private static async Task<long> AddAsync(ContentWorld world, long batch) =>
        Assert.NotNull((await world.RealWriter.AddPseudonymizedItemAsync(IngestionWorld.Domain, batch, PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)), Token)).ItemId);

    private static async Task<object?> MaterialAsync(ContentWorld world, long batch) => await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, Material, ("id", batch));
}
