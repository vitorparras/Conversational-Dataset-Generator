using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// Whether a refusal of the sample would be taken at a place, asked before its confirmation is shown: only at the first item the refusal is about, with the same answer the refusal gives
/// anywhere else, and with no event written and the batch still open.
/// </summary>
[Trait("Category", "Database")]
public sealed class RefusalConfirmationTests
{
    private const string Written = "SELECT (SELECT count(*) FROM public.custody_event) || ',' || (SELECT state FROM content.ingestion_batch WHERE id = @id)";

    private const string StripAt =
        "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET pseudonymized_text = NULL "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]; "
        + "ALTER TABLE content.item_text ENABLE TRIGGER USER";

    /// <summary>Writes the text of the item at one place of the sample again, as it is: the write takes its clearance away, and the item is withheld.</summary>
    private const string WithholdAt =
        "UPDATE content.item_text SET sanitized_text = sanitized_text "
        + "WHERE id = (string_to_array((SELECT review_sample FROM content.ingestion_batch WHERE id = @id), ',')::bigint[])[@place]";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData(1, BatchReviewOutcome.SamplePseudonymized)]
    [InlineData(2, null)]
    [InlineData(3, BatchReviewOutcome.SamplePseudonymized)]
    public async Task TheRefusalWithoutTheTextHoldsOnlyAtTheFirstSuchItem(int place, BatchReviewOutcome? expected)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world);
        _ = await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", 2));
        _ = await world.AsSuperuserAsync(StripAt, ("id", batch), ("place", 3));

        Assert.Equal(expected, await AskedAsync(world, batch, place, withheld: false));
    }

    [DatabaseTheory]
    [InlineData(1, true, BatchReviewOutcome.NotWithheld)]
    [InlineData(2, true, null)]
    [InlineData(3, true, BatchReviewOutcome.NotWithheld)]
    [InlineData(2, false, BatchReviewOutcome.Withheld)]
    public async Task TheRefusalAtAWithheldItemHoldsOnlyAtTheFirstSuchItemAndTheOtherRefusalNotThere(int place, bool withheld, BatchReviewOutcome? expected)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await DrawnAsync(world);
        _ = await world.AsSuperuserAsync(WithholdAt, ("id", batch), ("place", 2));
        _ = await world.AsSuperuserAsync(WithholdAt, ("id", batch), ("place", 3));
        Assert.Equal(2L, await world.AsSuperuserAsync(ItemTexts.WithheldItems, ("batch", batch)));

        Assert.Equal(expected, await AskedAsync(world, batch, place, withheld));
    }

    [DatabaseFact]
    public async Task ABatchWithoutASampleIsAnsweredAsTheRefusalAnswersIt()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);

        Assert.Equal(BatchReviewOutcome.NotSampled, await AskedAsync(world, batch, 1, withheld: false));
    }

    [Fact]
    public async Task AQuestionWithoutARequestIsRefused()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var refusals = new SampleRefusals(dataSource);

        var missing = await Assert.ThrowsAsync<ArgumentNullException>(() => refusals.BarredAsync(null!, withheld: false, Token));

        Assert.Equal("request", missing.ParamName);
    }

    [Theory]
    [InlineData(0, 1, 1, 1, "request.DomainId")]
    [InlineData(-1, 1, 1, 1, "request.DomainId")]
    [InlineData(1, 0, 1, 1, "request.BatchId")]
    [InlineData(1, -1, 1, 1, "request.BatchId")]
    [InlineData(1, 1, 0, 1, "request.ReviewerId")]
    [InlineData(1, 1, -1, 1, "request.ReviewerId")]
    [InlineData(1, 1, 1, 0, "request.Place")]
    [InlineData(1, 1, 1, -1, "request.Place")]
    public async Task AQuestionNamedByANumberThatIsNotPositiveIsRefusedByThatNumber(int domain, long batch, long reviewer, int place, string name)
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var refusals = new SampleRefusals(dataSource);
        var request = new BatchRefusing(domain, batch, reviewer, place);

        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => refusals.BarredAsync(request, withheld: false, Token));

        Assert.Equal(name, refused.ParamName);
    }

    /// <summary>The answer, once the question is shown to have written nothing.</summary>
    private static async Task<BatchReviewOutcome?> AskedAsync(BatchesWorld world, long batch, int place, bool withheld)
    {
        var before = await world.AsSuperuserAsync(Written, ("id", batch));
        var barred = await new SampleRefusals(world.DataSource).BarredAsync(new BatchRefusing(IngestionWorld.Domain, batch, IngestionWorld.Person, place), withheld, Token);
        Assert.Equal(before, await world.AsSuperuserAsync(Written, ("id", batch)));
        return barred;
    }

    /// <summary>A batch of three items with the text, drawn whole.</summary>
    private static async Task<long> DrawnAsync(BatchesWorld world)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        for (var item = 0; item < 3; item++)
        {
            _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        }

        Assert.Equal(BatchReviewOutcome.Drawn, (await new BatchReviews(world.DataSource, 3).DrawAsync(new BatchSampling(IngestionWorld.Domain, batch, IngestionWorld.Person), Token)).Outcome);
        return batch;
    }
}
