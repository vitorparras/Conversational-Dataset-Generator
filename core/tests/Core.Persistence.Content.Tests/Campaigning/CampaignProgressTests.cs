using Core.Agreement;
using Core.Host.Campaigning;
using Core.Ingestion.Contracts.Measuring;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>
/// The campaign in the progress follows the rule of the batches (0088): its first reading publishes its counts, and a change of a part by less than the limit, the total among them, gives
/// the counts of before and their date.
/// </summary>
[Trait("Category", "Database")]
public sealed class CampaignProgressTests
{
    private const int Limit = 5;
    private const string Published = "SELECT parts::text, coalesce(told::text, '') FROM content.published_count WHERE campaign_id IS NOT NULL";

    // The second message replicates the first: counted once the two items are one, counted every time they are two. Neither is written after the batch is accepted.
    private const string Replicate =
        "ALTER TABLE content.replication_occurrence DISABLE TRIGGER USER; ALTER TABLE content.replication_mark DISABLE TRIGGER USER; "
        + "INSERT INTO content.replication_occurrence (domain_id, batch_id, item_id, message_position, text_digest, sender_digest, text_length, said_at) "
        + "SELECT t.domain_id, t.batch_id, t.id, 0, repeat('a', 64), repeat('b', 64), 40, now() FROM content.item_text t WHERE t.id IN (@first, @item); "
        + "INSERT INTO content.replication_mark (domain_id, batch_id, item_id, message_position, first_item_id, first_message_position) "
        + "SELECT t.domain_id, t.batch_id, t.id, 0, @first, 0 FROM content.item_text t WHERE t.id = @item; "
        + "ALTER TABLE content.replication_occurrence ENABLE TRIGGER USER; ALTER TABLE content.replication_mark ENABLE TRIGGER USER";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CampaignFollowsTheSameRule()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var opened = await ready.OpenedAsync();
        var reader = await ready.World.Content.PersonAsync("zqx-active");
        var counts = new ProgressCounts(ready.World.Content.DataSource);
        var first = await counts.ReadAsync(reader, 1, Limit, Token);
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(ready.World, ready.Comments[0], ready.World.First));

        var second = await counts.ReadAsync(reader, 1, Limit, Token);

        // Two comments, none read yet: nothing decided, nothing waiting, none read twice; one reading after moves one item to waiting, less than the limit.
        Assert.Equal((opened.Number, true, new ToldCampaign(0, 0, 0, 2)), StateOf(first));
        Assert.Equal(first.Campaign, second.Campaign);
        Assert.Equal(["{0,0,2,0,2,2}"], await PublishedAsync(ready.World.Content.Database));
    }

    [DatabaseFact]
    public async Task CampaignChangedByTheLimitPublishesAnew()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var opened = await ready.OpenedAsync();
        var reader = await ready.World.Content.PersonAsync("zqx-active");
        var counts = new ProgressCounts(ready.World.Content.DataSource);
        var first = await counts.ReadAsync(reader, 1, 1, Token);
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(ready.World, ready.Comments[0], ready.World.First));

        var second = await counts.ReadAsync(reader, 1, 1, Token);

        // With the limit of one, the reading that moves one item to waiting changes each part that changed by the limit: the campaign publishes anew, at a later moment.
        Assert.Equal((opened.Number, true, new ToldCampaign(0, 1, 0, 2)), StateOf(second));
        Assert.True(second.Campaign!.PublishedAt > first.Campaign!.PublishedAt);
        Assert.Equal(["{0,1,1,0,2,2}"], await PublishedAsync(ready.World.Content.Database));
    }

    [DatabaseFact]
    public async Task EveryMeasurementKeptIsWeighedWhenTheCampaignPublishes()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        List<IReadOnlyList<Measurement>> weighed = [];
        var counts = new ProgressCounts(ready.World.Content.DataSource, (kept, _, _, _) =>
        {
            weighed.Add(kept);
            return [];
        });
        _ = await counts.ReadAsync(ready.Evaluator, 1, 1, Token);
        _ = await ready.World.Content.AsSuperuserAsync(Replicate, ("first", ready.Items[0]), ("item", ready.Items[1]));
        await ready.AgreeAsync(0, 1);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        await ready.AgreeAsync(2, 3);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id, everyReplicated: true));

        _ = await counts.ReadAsync(ready.Evaluator, 1, 1, Token);

        // None before the first; then the two, the last first, each with where the campaign was, whichever way it counted.
        Assert.Equal(2, weighed.Count);
        Assert.Empty(weighed[0]);
        Assert.Equal([(true, true, new ToldCampaign(4, 0, 4, 4)), (false, true, new ToldCampaign(2, 0, 2, 4))], weighed[1].Select(one => (one.Base.EveryReplicated, one.EveryoneTwice, one.Beside!.At)));

        // Every item is one when every occurrence counts; the item that repeats the first is not another when each message counts once.
        Assert.Equal([(4, 0), (1, 1)], weighed[1].Select(one => MeasurementText.Parse(one.Results).All.Observed.Base).Select(counted => (counted.Items, counted.Replicated)));
    }

    [DatabaseFact]
    public async Task MeasurementAfterTheProgressKeepsWhatItToldAndHidesTheOnesLeftOut()
    {
        await using var ready = await MeasurementCase.CreateAsync(items: 5);
        var campaign = await ready.OpenAsync();
        var counts = new ProgressCounts(ready.World.Content.DataSource);
        await ready.AgreeAsync(0, 1);
        var told = await counts.ReadAsync(ready.Evaluator, 1, MeasurementCase.Limit, Token);
        await ready.AgreeAsync(2);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id, everyReplicated: true));

        var kept = await ready.KeptAsync(campaign.Id);
        var after = await counts.ReadAsync(ready.Evaluator, 1, MeasurementCase.Limit, Token);

        // Two of the five told, then three measured: one away, so both measurements hide the undecided and the repeated, and with them how many the one is. The two never read reach the limit, so the total told hides nothing. The progress goes on telling the two, since what it tells changes only when it publishes anew.
        Assert.Equal(2, ShownTwice(told));
        Assert.Equal([2, 2], kept.Select(one => one.ReadTwice));
        Assert.All(ToldMeasurement.Of(kept, MeasurementCase.Limit), one => Assert.Equal((3, null, null), (one.Shown?.Total.Items, one.Shown?.Undecided.Items, one.Shown?.Replicated.Items)));
        Assert.Equal(2, ShownTwice(after));
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MeasurementKeepsNoCountTheProgressDidNotTell(bool opened)
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0, 1, 2);
        if (opened)
        {
            // Three of the four: the one left is too few to tell, so the count hides.
            var hidden = await new ProgressCounts(ready.World.Content.DataSource).ReadAsync(ready.Evaluator, 1, MeasurementCase.Limit, Token);
            Assert.Null(ShownTwice(hidden));
        }

        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var kept = Assert.Single(await ready.KeptAsync(campaign.Id));
        var told = Assert.Single(ToldMeasurement.Of([kept], MeasurementCase.Limit));
        Assert.Null(kept.ReadTwice);

        // The progress went on telling the total: the four less the three measured are the one left, so the measurement hides whole. Unopened, it told nothing to take the three from.
        Assert.Equal(opened ? (null, Concealment.Together) : (3, Concealment.None), (told.Shown?.Total.Items, told.Withheld));
    }

    [DatabaseFact]
    public async Task MeasurementOfEveryItemHidesNothingBesideTheCountTheProgressHid()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0, 1, 2);
        var hidden = await new ProgressCounts(ready.World.Content.DataSource).ReadAsync(ready.Evaluator, 1, MeasurementCase.Limit, Token);
        await ready.AgreeAsync(3);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var kept = Assert.Single(await ready.KeptAsync(campaign.Id));
        var shown = Assert.Single(ToldMeasurement.Of([kept], MeasurementCase.Limit)).Shown;

        // The three the progress hid are one away from the four measured, and hide nothing, since nobody was told them; the total it told is the four measured.
        Assert.Null(ShownTwice(hidden));
        Assert.Null(kept.ReadTwice);
        Assert.Equal((4, 0, 0), (shown?.Total.Items, shown?.Undecided.Items, shown?.Replicated.Items));
    }

    [DatabaseFact]
    public async Task CampaignNeverMeasuredTellsOnlyWhatTheProgressTells()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        var counts = new ProgressCounts(ready.World.Content.DataSource);
        await ready.AgreeAsync(0, 1);
        var unopened = await ready.SeriesAsync(campaign.Id, ready.Evaluator);
        _ = await counts.ReadAsync(ready.Evaluator, 1, MeasurementCase.Limit, Token);
        var told = await ready.SeriesAsync(campaign.Id, ready.Evaluator);
        await ready.AgreeAsync(2);
        var later = await ready.SeriesAsync(campaign.Id, ready.Evaluator);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        var measured = await ready.SeriesAsync(campaign.Id, ready.Evaluator);

        // Nothing before the progress opened, then its two; the third item read since is not told, since three less two would give it back; and nothing once there is a measurement.
        Assert.Equal([null, 2, 2, null], new[] { unopened, told, later, measured }.Select(series => series.ReadTwice));
    }

    [DatabaseFact]
    public async Task CampaignNeverMeasuredHidesTheCountTheProgressHides()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync();
        await ready.AgreeAsync(0, 1, 2);
        var hidden = await new ProgressCounts(ready.World.Content.DataSource).ReadAsync(ready.Evaluator, 1, MeasurementCase.Limit, Token);

        // Three of the four: the one left is too few to tell, here as in the progress.
        Assert.Null(ShownTwice(hidden));
        Assert.Null((await ready.SeriesAsync(campaign.Id, ready.Evaluator)).ReadTwice);
    }

    [DatabaseFact]
    public async Task ItemEmptiedDoesNotReachTheTotal()
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.OpenedAsync();
        var reader = await ready.World.Content.PersonAsync("zqx-active");
        var counts = new ProgressCounts(ready.World.Content.DataSource);
        var first = await counts.ReadAsync(reader, 1, Limit, Token);
        var emptied = await ready.World.Content.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(ready.World.Curator), 1, ready.Comments[0], EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);

        var second = await counts.ReadAsync(reader, 1, Limit, Token);

        // The item emptied leaves the campaign, one less than the limit: the total of before stays, with its date, so that it never tells the one emptied.
        Assert.Equal(2, second.Campaign!.Counts.Items);
        Assert.Equal(first.Campaign!.PublishedAt, second.Campaign.PublishedAt);
        Assert.Equal(["{0,0,2,0,2,2}"], await PublishedAsync(ready.World.Content.Database));
    }

    /// <summary>The items read more than once, as the screen of the progress shows them of what it read.</summary>
    private static long? ShownTwice(ProgressRead read)
    {
        var counts = Assert.IsType<ProgressCampaign>(read.Campaign).Counts;
        return counts.Shown(CampaignNumbers.Twice, counts.Twice);
    }

    /// <summary>The campaign read and where it was, whatever was told of it.</summary>
    private static (int Number, bool Open, ToldCampaign Counts) StateOf(ProgressRead read)
    {
        var campaign = Assert.IsType<ProgressCampaign>(read.Campaign);
        return (campaign.Number, campaign.Open, campaign.Counts with { Told = CampaignNumbers.None, Highest = 0, Fallen = false });
    }

    /// <summary>What is kept of the campaign counts published, the parts or what the screens told, read by the superuser, whom the row policy does not hold to a domain declared.</summary>
    internal static async Task<IReadOnlyList<string>> PublishedAsync(ScratchDatabase database, bool told = false)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(Published, connection);
        await using var reader = await command.ExecuteReaderAsync(Token);
        List<string> published = [];
        while (await reader.ReadAsync(Token))
        {
            published.Add(reader.GetString(told ? 1 : 0));
        }

        return published;
    }
}
