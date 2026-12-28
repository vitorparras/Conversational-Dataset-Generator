using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A campaign opens whole or not at all, one at a time in a domain, keeps what was declared, says how far its reading went and closes once, each with its event in the chain.</summary>
[Trait("Category", "Database")]
public sealed class CampaignTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CampaignMissingAPointIsRefusedNamingIt()
    {
        await using var ready = await CampaignCase.CreateAsync();

        var refused = await ready.OpenAsync(ready.Declared with { FloorPercent = null, Suggestion = null });
        var notAnnotating = await ready.OpenAsync(ready.Declared with { People = [ready.World.First, ready.World.Arbiter] });

        Assert.Equal(CampaignOutcome.Defective, refused.Outcome);
        Assert.Equal([CampaignDefect.Floor, CampaignDefect.SuggestionMissing], refused.Defects);
        Assert.Equal([CampaignDefect.PersonNotAnnotating], notAnnotating.Defects);
        Assert.Equal(0L, await ready.World.Content.InDomainAsync(1, CampaignCase.Count));
        Assert.Empty(await ready.EventsAsync());
    }

    [DatabaseFact]
    public async Task OpenedCampaignIsReadBackAsItWasDeclaredWithTheItemsOfItsForm()
    {
        await using var ready = await CampaignCase.CreateAsync();

        var opened = await ready.OpenedAsync();

        Assert.Equivalent(ready.Declared, opened.Declared, strict: true);
        Assert.Equal((1, SeededAnnotations.Version, null), (opened.Number, opened.TaxonomyVersion, opened.ClosedAt));
        Assert.Equal(["zqx-active", "zqx-anotadora-b"], opened.People.Select(person => person.Name));
        Assert.Equal((2, new CampaignProgress(2, 0)), (opened.Items, opened.Progress));
        Assert.Equal(
            string.Join(',', ready.Comments),
            await ready.World.Content.InDomainAsync(1, "SELECT string_agg(item_id::text, ',' ORDER BY item_id) FROM content.campaign_item"));
        Assert.Equal([$"{opened.Id}|campaign_opened|administrative_act|{ready.World.Curator}"], await ready.EventsAsync());
        Assert.Null(await ready.Campaigns.LatestAsync(2, Token));
    }

    [DatabaseFact]
    public async Task CampaignThatStopsWhenAllIsDecidedKeepsNoDay()
    {
        await using var ready = await CampaignCase.CreateAsync();

        var result = await ready.OpenAsync(ready.Declared with { Stop = CampaignStop.AllDecided });

        Assert.Equal(CampaignOutcome.Done, result.Outcome);
        var kept = (await ready.LatestAsync()).Declared;
        Assert.Equal((CampaignStop.AllDecided, null), (kept.Stop, kept.StopOn));
    }

    [DatabaseFact]
    public async Task SecondOpenCampaignIsRefused()
    {
        await using var ready = await CampaignCase.CreateAsync();

        var both = await Task.WhenAll(ready.OpenAsync(ready.Declared), ready.OpenAsync(ready.Declared));
        var later = await ready.OpenAsync(ready.Declared);

        Assert.Equal([CampaignOutcome.Done, CampaignOutcome.Defective], both.Select(result => result.Outcome).Order());
        Assert.All([.. both.Where(result => result.Outcome == CampaignOutcome.Defective), later], result => Assert.Equal([CampaignDefect.AnotherOpen], result.Defects));
        Assert.Equal(1L, await ready.World.Content.InDomainAsync(1, CampaignCase.Count));
        _ = Assert.Single(await ready.EventsAsync());
    }

    [DatabaseFact]
    public async Task ClosedCampaignStaysClosedAndMakesRoomForTheNext()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var first = await ready.OpenedAsync();

        var closed = new[] { await ready.CloseAsync(first.Id), await ready.CloseAsync(first.Id) };
        var read = await ready.LatestAsync();
        var second = await ready.OpenedAsync();

        Assert.Equal([CampaignOutcome.Done, CampaignOutcome.NotOpen], closed);
        Assert.Equal((first.Id, true), (read.Id, read.ClosedAt >= read.OpenedAt));
        Assert.Equal((2, null), (second.Number, second.ClosedAt));
        Assert.Equal(
            [
                $"{first.Id}|campaign_opened|administrative_act|{ready.World.Curator}", $"{first.Id}|campaign_closed|administrative_act|{ready.World.Curator}",
                $"{second.Id}|campaign_opened|administrative_act|{ready.World.Curator}",
            ],
            await ready.EventsAsync());
    }

    [DatabaseFact]
    public async Task OnlyWhoCuratesOpensAndCloses()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var annotator = new CampaignAct(1, ready.World.First);

        var opening = await ready.Campaigns.OpenAsync(annotator, ready.Declared, CampaignCase.Setting, Token);
        var opened = await ready.OpenedAsync();
        var closing = await ready.Campaigns.CloseAsync(annotator, opened.Id, Token);

        Assert.Equal((CampaignOutcome.NotCuration, CampaignOutcome.NotCuration), (opening.Outcome, closing.Outcome));
        Assert.Null((await ready.LatestAsync()).ClosedAt);
    }

    [DatabaseFact]
    public async Task ItemIsDecidedWhenEveryoneOfTheCampaignWhoStillAnnotatesHasReadIt()
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.OpenedAsync();

        await ReadAsync(ready, ready.Comments[0], ready.World.First);
        var one = await DecidedAsync(ready);
        await ReadAsync(ready, ready.Comments[0], ready.World.Second);
        await ReadAsync(ready, ready.Comments[1], ready.World.First);
        var both = await DecidedAsync(ready);
        await SeededGrants.RevokeAsync(ready.World.Content.Database, ready.World.Second, "zqx-domain-a");
        var without = await DecidedAsync(ready);

        Assert.Equal((0, 1, 2), (one, both, without));
    }

    [DatabaseFact]
    public async Task ItemEmptiedAfterTheOpeningLeavesTheReadingAndNotTheTotal()
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.OpenedAsync();

        var emptied = await ready.World.Content.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(ready.World.Curator), 1, ready.Comments[0], EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
        var latest = await ready.LatestAsync();

        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
        Assert.Equal((2, 1), (latest.Items, latest.Progress.Items));
    }

    [DatabaseFact]
    public async Task CampaignWithEveryItemEmptiedShowsNoProgressAndStillCloses()
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.OpenedAsync();
        foreach (var comment in ready.Comments)
        {
            var emptied = await ready.World.Content.Emptier.EmptyAsync(
                new ItemEmptying(ContentActor.Person(ready.World.Curator), 1, comment, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
            Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
        }

        var latest = await ready.LatestAsync();

        Assert.Equal((2, new CampaignProgress(0, 0)), (latest.Items, latest.Progress));
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync(latest.Id));
        Assert.Equal(0, (await ready.LatestAsync()).LackedAtClosing);
    }

    [DatabaseFact]
    public async Task ClosingBeforeTheStopStaysWrittenWhoeverLeavesLater()
    {
        await using var ready = await CampaignCase.CreateAsync();
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { Stop = CampaignStop.AllDecided, StopOn = null })).Outcome);
        foreach (var comment in ready.Comments)
        {
            await ReadAsync(ready, comment, ready.World.First);
        }

        await ReadAsync(ready, ready.Comments[0], ready.World.Second);
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync((await ready.LatestAsync()).Id));
        await SeededGrants.RevokeAsync(ready.World.Content.Database, ready.World.Second, "zqx-domain-a");

        var closed = await ready.LatestAsync();

        Assert.Equal((1, 0, false), (closed.LackedAtClosing, closed.Progress.Lacking, closed.ReachedStop(DateTimeOffset.UtcNow)));
    }

    [DatabaseFact]
    public async Task SuggestionFollowsTheCampaignOpen()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var asking = new CampaignAct(1, ready.World.First);

        var none = await ready.Campaigns.CurrentAsync(asking, Token);
        var hiding = await ready.OpenedAsync();
        var hidden = await ready.Campaigns.CurrentAsync(asking, Token);
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync(hiding.Id));
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { Suggestion = true })).Outcome);
        var shown = await ready.Campaigns.CurrentAsync(asking, Token);

        Assert.Null(none);
        Assert.Equal((new OpenCampaign(hiding.Id, Suggests: false), new OpenCampaign((await ready.LatestAsync()).Id, Suggests: true)), (hidden, shown));
    }

    [DatabaseFact]
    public async Task BrokenChainOpensNoCampaign()
    {
        await using var ready = await CampaignCase.CreateAsync();
        await ready.World.Content.BreakTheChainAsync();

        var refused = await ready.OpenAsync(ready.Declared);

        Assert.Equal((CampaignOutcome.NotRecorded, CustodyOutcome.ChainBroken), (refused.Outcome, refused.Refusal?.Outcome));
        Assert.Equal(0L, await ready.World.Content.InDomainAsync(1, CampaignCase.Count));
    }

    [DatabaseFact]
    public async Task WhoAnnotatesIsNotToldWhoElseDoes()
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.OpenedAsync();
        const string People = "SELECT string_agg(person_id::text, ',' ORDER BY person_id) FROM content.campaign_person";

        Assert.Equal($"{ready.World.First}", await ready.World.AsAsync(ContentActor.Person(ready.World.First), People));
        Assert.Equal($"{ready.World.First},{ready.World.Second}", await ready.World.AsAsync(ContentActor.Person(ready.World.Curator), People));
    }

    private static async Task ReadAsync(CampaignCase ready, long item, long person) =>
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(ready.World, item, person));

    private static async Task<int> DecidedAsync(CampaignCase ready) => (await ready.LatestAsync()).Progress.Decided;
}
