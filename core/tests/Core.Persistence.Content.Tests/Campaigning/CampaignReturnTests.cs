using System.Globalization;
using System.Text.Json;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Drafting;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>Part of what each person annotates goes back to their list after the interval the campaign declared, and nothing but the time tells it from what they never read.</summary>
[Trait("Category", "Database")]
public sealed class CampaignReturnTests
{
    private const string Returning =
        "SELECT string_agg(item_id::text, ',' ORDER BY position) FROM content.assignment WHERE person_id = @person AND passage = 2 AND campaign_id = (SELECT max(id) FROM content.campaign)";

    /// <summary>Marks the one message of the item as repeated by itself; the mark needs the occurrence it is of, and neither is written after the batch is accepted.</summary>
    internal const string Replicate =
        "ALTER TABLE content.replication_occurrence DISABLE TRIGGER USER; ALTER TABLE content.replication_mark DISABLE TRIGGER USER; "
        + "INSERT INTO content.replication_occurrence (domain_id, batch_id, item_id, message_position, text_digest, sender_digest, text_length, said_at) "
        + "SELECT t.domain_id, t.batch_id, t.id, 0, repeat('a', 64), repeat('b', 64), 40, now() FROM content.item_text t WHERE t.id = @item; "
        + "INSERT INTO content.replication_mark (domain_id, batch_id, item_id, message_position, first_item_id, first_message_position) "
        + "SELECT t.domain_id, t.batch_id, t.id, 0, t.id, 0 FROM content.item_text t WHERE t.id = @item; "
        + "ALTER TABLE content.replication_occurrence ENABLE TRIGGER USER; ALTER TABLE content.replication_mark ENABLE TRIGGER USER";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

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

    // A draft of the whole begun before the interval, still offered when the item comes back, would tell the person that they had been there, however late it was changed.
    [DatabaseFact]
    public async Task ItemComesBackOnlyWithNoDraftOfTheWholeFromBeforeTheInterval()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var (world, person) = (ready.World, ready.World.First);
        var (_, items) = await world.MaterialAsync("conversation", 2, covered: false);
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { Form = "conversation", RepeatPercent = 100, RepeatDays = 1 })).Outcome);
        var (drafts, whole) = (new AnnotationDrafts(world.Content.DataSource, TimeSpan.FromDays(7)), new AnnotationDraft { Categories = "zqx-cat-a", Principal = "zqx-cat-a", Whole = true });
        var unread = await ReachesAsync(world, person, items);
        _ = await drafts.KeepAsync(1, person, items[0], whole, Token);
        await AnnotateAsync(ready, person, [.. items]);

        var recorded = await ReachesAsync(world, person, items);
        await CampaignCase.AgeAsync(world, TimeSpan.FromDays(1));
        var due = await ReachesAsync(world, person, items);
        _ = await drafts.KeepAsync(1, person, items[0], whole, Token);
        var changed = await ReachesAsync(world, person, items);
        _ = await world.Content.AsSuperuserAsync("UPDATE content.annotation_draft SET saved_at = saved_at - @by", ("by", TimeSpan.FromDays(8)));
        var expired = await ReachesAsync(world, person, items);
        _ = await drafts.KeepAsync(1, person, items[0], whole, Token);

        Assert.Equal([ItemReach.FirstReading, ItemReach.FirstReading], unread);
        Assert.Equal([ItemReach.ForTheWhole, ItemReach.None], recorded);
        Assert.Equal([ItemReach.ForTheWhole, ItemReach.SecondReading], due);
        Assert.Equal(due, changed);
        Assert.Equal([ItemReach.SecondReading, ItemReach.SecondReading], expired);
        Assert.Equal([ItemReach.SecondReading, ItemReach.SecondReading], await ReachesAsync(world, person, items));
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
        var first = await ready.ReadAsync(ready.Item, ready.World.First);
        await CampaignCase.AgeAsync(ready.World, TimeSpan.FromDays(7));
        _ = await ready.ReadAsync(ready.Item, ready.World.First, DivergenceCase.CategoryB);
        var alone = await ready.StandingOfAsync(ready.Item);

        var second = await ready.ReadAsync(ready.Item, ready.World.Second, DivergenceCase.CategoryB);

        // The second reading of the first person agrees with the other one, and the divergence is still between the two first readings.
        Assert.Null(alone.DivergenceId);
        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"{first},{second}"),
            await ready.SeenAsync("SELECT string_agg(concat_ws(',', first_annotation_id, second_annotation_id), ';') FROM content.divergence"));
    }

    private static List<long> Sorted(string items) => [.. items.Split(',').Select(item => long.Parse(item, CultureInfo.InvariantCulture)).Order()];

    private static async Task<List<ItemReach>> ReachesAsync(AssignmentWorld world, long person, IReadOnlyList<long> items)
    {
        var reaches = new List<ItemReach>();
        foreach (var item in items)
        {
            reaches.Add(await world.Work.ReachAsync(1, person, item, Token));
        }

        return reaches;
    }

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
