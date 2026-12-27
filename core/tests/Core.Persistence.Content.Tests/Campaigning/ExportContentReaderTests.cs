using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the files of an export are made of is gathered from one snapshot, and no text leaves the reader before the chain took the events of its block.</summary>
[Trait("Category", "Database")]
public sealed class ExportContentReaderTests
{
    private const string Text = "pseudonimizado zqx";
    private const string Step = "pseudonymized_text_read";

    // The events, the writings they came in, the items they are of and the people who acted.
    private const string Events =
        "SELECT concat_ws('|', count(*), count(DISTINCT xmin::text), count(DISTINCT item_id), count(actor_person_id)) FROM public.custody_event WHERE step = '" + Step + "'";

    [DatabaseFact]
    public async Task WhatIsWrittenMeanwhileDoesNotMixTwoStates()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2);

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign, After(async () =>
        {
            _ = await ready.ReadAsync(3, ready.World.First);
            await ready.EmptyAsync(0);
        }));
        var later = await ExportGathered.AskAsync(ready.World, campaign);

        Assert.Equal([Text, Text, Text, Text], gathered.Items.Select(item => item.Text));
        Assert.Equal(6, gathered.Readings.Count);
        Assert.Equal(ContentReadOutcome.Emptied, later.Reason);
    }

    [DatabaseFact]
    public async Task ReadingsEnterTheChainInGroups()
    {
        await using var ready = await CreateAsync(items: 501);
        var campaign = (await ready.OpenAsync()).Id;

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign);

        Assert.Equal(501, gathered.Items.Count(item => item.Text == Text));
        Assert.Equal("501|2|501|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task NoTextLeavesWhenTheChainRefuses()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ReversalReveals.RefuseInTheChainAsync(ready.World.Content, Step);

        var gathering = await ExportGathered.AskAsync(ready.World, campaign);

        Assert.Null(gathering.Content);
        Assert.Equal((await CodesAsync(ready))[0], gathering.Unread);
        Assert.Equal(ContentReadOutcome.NotRecorded, gathering.Reason);
        Assert.Equal("0|0|0|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task ItemWithoutItsTextStopsEverythingByItsCode()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.EmptyAsync(2);

        var gathering = await ExportGathered.AskAsync(ready.World, campaign);

        Assert.Equal(new ExportGathering { Unread = (await CodesAsync(ready))[2], Reason = ContentReadOutcome.Emptied }, gathering);
    }

    [DatabaseFact]
    public async Task NothingIsReadWhenNothingMayLeaveOrThereIsNoSuchCampaign()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;

        var refused = await ExportGathered.AskAsync(ready.World, campaign, _ => null);
        var unknown = await ExportGathered.AskAsync(ready.World, campaign + 100);

        Assert.Equal((new ExportGathering(), new ExportGathering()), (refused, unknown));
        Assert.Equal("0|0|0|0", await ready.World.Content.ScalarAsync(Events));
    }

    [DatabaseFact]
    public async Task OnlyWhatWasChosenIsGatheredAndTheUndecidableGoesWithoutItsText()
    {
        await using var ready = await CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ready.AgreeAsync(0, 1, 2);
        var codes = await CodesAsync(ready);

        var gathered = await ExportGathered.ContentAsync(ready.World, campaign, _ => new ExportChoice([codes[0]], [codes[1]]));

        Assert.Equal([codes[0]], gathered.Items.Select(item => item.Code));
        Assert.Equal([codes[0], codes[0], codes[1], codes[1]], gathered.Readings.Select(reading => reading.Item));
        Assert.Equal(new[] { codes[0], codes[1] }.Order(StringComparer.Ordinal), gathered.Batches.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(4, gathered.Campaign.Drawn.Count);
        Assert.Equal("1|1|1|0", await ready.World.Content.ScalarAsync(Events));
    }

    // The rule answers at once, so the writing is waited for here, off the context of the test.
    private static ExportChoosing After(Func<Task> write) => facts =>
    {
        Task.Run(write).GetAwaiter().GetResult();
        return ExportGathered.Everything(facts);
    };

    private static async Task<MeasurementCase> CreateAsync(int items = 4)
    {
        var ready = await MeasurementCase.CreateAsync(items);
        await ExportGathered.GiveTheTextAsync(ready.World);
        return ready;
    }

    private static async Task<IReadOnlyList<string>> CodesAsync(MeasurementCase ready)
    {
        var codes = await CampaignCase.ItemCodesAsync(ready.World);
        return [.. ready.Items.Select(item => codes[item])];
    }
}
