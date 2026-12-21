using System.Globalization;
using System.Text.Json;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>Part of what each person annotates goes back to their list after the interval the campaign declared, and nothing but the time tells it from what they never read.</summary>
[Trait("Category", "Database")]
public sealed class CampaignReturnTests
{
    private const string Returning =
        "SELECT string_agg(item_id::text, ',' ORDER BY position) FROM content.assignment WHERE person_id = @person AND passage = 2 AND campaign_id = (SELECT max(id) FROM content.campaign)";

    // The mark needs the occurrence it is of, and neither is written after the batch is accepted.
    private const string Replicate =
        "ALTER TABLE content.replication_occurrence DISABLE TRIGGER USER; ALTER TABLE content.replication_mark DISABLE TRIGGER USER; "
        + "INSERT INTO content.replication_occurrence (domain_id, batch_id, item_id, message_position, text_digest, sender_digest, text_length, said_at) "
        + "SELECT t.domain_id, t.batch_id, t.id, 0, repeat('a', 64), repeat('b', 64), 40, now() FROM content.item_text t WHERE t.id = @item; "
        + "INSERT INTO content.replication_mark (domain_id, batch_id, item_id, message_position, first_item_id, first_message_position) "
        + "SELECT t.domain_id, t.batch_id, t.id, 0, t.id, 0 FROM content.item_text t WHERE t.id = @item; "
        + "ALTER TABLE content.replication_occurrence ENABLE TRIGGER USER; ALTER TABLE content.replication_mark ENABLE TRIGGER USER";

    [DatabaseFact]
    public async Task ItemComesBackOnlyAfterTheInterval()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var (world, person) = (ready.World, ready.World.First);
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { RepeatPercent = 50 })).Outcome);
        var returning = await ReturningAsync(ready, person);
        await AnnotateAsync(ready, person, [.. ready.Comments]);

        var atOnce = await world.MineAsync(person);
        await CampaignCase.AgeAsync(world, TimeSpan.FromDays(7) - TimeSpan.FromHours(1));
        var before = await world.MineAsync(person);
        await CampaignCase.AgeAsync(world, TimeSpan.FromHours(1));
        var after = await world.MineAsync(person);
        await AnnotateAsync(ready, person, long.Parse(returning, CultureInfo.InvariantCulture));

        Assert.Equal((string.Empty, string.Empty, returning), (atOnce, before, after));
        Assert.Empty(await world.MineAsync(person));
    }

    [DatabaseFact]
    public async Task CorrectionDoesNotStandForTheSecondReading()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var (world, person) = (ready.World, ready.World.First);
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { RepeatPercent = 50 })).Outcome);
        var returning = await ReturningAsync(ready, person);
        var item = long.Parse(returning, CultureInfo.InvariantCulture);
        await AnnotateAsync(ready, person, [.. ready.Comments.Where(other => other != item)]);
        var first = await CampaignCase.RecordAsync(world, SeededAnnotations.Row(1, person, item));
        await CampaignCase.AgeAsync(world, TimeSpan.FromDays(7));

        var corrected = await CampaignCase.RecordAsync(world, SeededAnnotations.Row(1, person, item, "zqx-cat-b") with { Corrects = first.Id });

        Assert.Equal(AnnotationOutcome.Recorded, corrected.Outcome);
        Assert.Equal(returning, await world.MineAsync(person));
    }

    [DatabaseFact]
    public async Task OpeningDrawsWhatComesBackAmongWhatIsNewAndUnique()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var (_, more) = await ready.World.MaterialAsync("comment", 2, covered: false);
        var before = await ready.OpenedAsync();
        await AnnotateAsync(ready, ready.World.First, ready.Comments[0]);
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync(before.Id));
        _ = await ready.World.Content.AsSuperuserAsync(Replicate, ("item", more[0]));

        // Of the four, three can be drawn for two people: the first one was read by one of them.
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { PairPercent = 75, RepeatPercent = 100 })).Outcome);

        var (first, second) = (await ready.World.MineAsync(ready.World.First), await ready.World.MineAsync(ready.World.Second));
        Assert.Equal([ready.Comments[1], more[1]], Sorted(await ReturningAsync(ready, ready.World.First)));
        Assert.Equal([ready.Comments[0], ready.Comments[1], more[1]], Sorted(await ReturningAsync(ready, ready.World.Second)));
        Assert.Equal((3, 4), (Sorted(first).Count, Sorted(second).Count));
        Assert.Equal(1L, await ready.World.Content.InDomainAsync(1, "SELECT count(DISTINCT seed) FROM content.assignment WHERE campaign_id = (SELECT max(id) FROM content.campaign)"));
        var made = $"campaign|{(await ready.LatestAsync()).Id}|assignment_made|";
        Assert.Equal(2, (await ready.World.EventsAsync()).Count(line => line.StartsWith(made, StringComparison.Ordinal)));
    }

    [DatabaseFact]
    public async Task SecondPassStaysOutOfTheMeasureBetweenPeople()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ready.OpenAsync(repeatPercent: 100);
        await ready.AgreeAsync(0, 1, 2);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));
        await CampaignCase.AgeAsync(ready.World, TimeSpan.FromDays(7));
        _ = await ready.ReadAsync(0, ready.World.First, MeasurementCase.CategoryB);
        _ = await ready.ReadAsync(1, ready.World.First);

        // The items not read again fall by two and the ones compared rise by two, which the limit of the case lets through.
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign.Id));

        var (after, before) = (await ready.KeptAsync(campaign.Id)) is [var last, var first] ? (last, first) : throw new InvalidOperationException("Two measurements are kept.");
        using var results = JsonDocument.Parse(after.Results);
        using var earlier = JsonDocument.Parse(before.Results);
        Assert.All(["people", "all", "without_accepted", "suggestion"], part => Assert.Equal(earlier.RootElement.GetProperty(part).GetRawText(), results.RootElement.GetProperty(part).GetRawText()));
        var consistency = results.RootElement.GetProperty("consistency").EnumerateArray().Select(person => (
            NotReturned: person.GetProperty("not_returned").GetInt32(), Items: person.GetProperty("all").GetProperty("base").GetProperty("items").GetInt32(),
            Value: person.GetProperty("all").GetProperty("total").GetProperty("value").GetRawText()));
        Assert.Equal([(2, 2, "0.5"), (4, 0, "null")], consistency.OrderBy(person => person.NotReturned));
        Assert.Equal(before.LaterReadings + 2, after.LaterReadings);
    }

    [DatabaseFact]
    public async Task SecondPassOpensNoDivergence()
    {
        await using var ready = await DivergenceCase.CreateAsync(repeatPercent: 100);
        _ = await ready.ReadAsync(ready.Item, ready.World.First);
        _ = await ready.ReadAsync(ready.Item, ready.World.Second);
        var before = await ready.StandingOfAsync(ready.Item);
        await CampaignCase.AgeAsync(ready.World, TimeSpan.FromDays(7));

        _ = await ready.ReadAsync(ready.Item, ready.World.First, DivergenceCase.CategoryB);

        Assert.Null(before.DivergenceId);
        Assert.Equal(before, await ready.StandingOfAsync(ready.Item));
    }

    private static List<long> Sorted(string items) => [.. items.Split(',').Select(item => long.Parse(item, CultureInfo.InvariantCulture)).Order()];

    private static async Task<string> ReturningAsync(CampaignCase ready, long person) =>
        Assert.IsType<string>(await ready.World.Content.InDomainAsync(ContentActor.Person(ready.World.Curator), 1, Returning, ("person", person)));

    private static async Task AnnotateAsync(CampaignCase ready, long person, params long[] items)
    {
        foreach (var item in items)
        {
            Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, SeededAnnotations.Row(1, person, item))).Outcome);
        }
    }
}
