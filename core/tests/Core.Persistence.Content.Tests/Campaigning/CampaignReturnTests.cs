using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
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
