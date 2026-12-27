using Core.Export;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A set is gathered only while it is the one asked for, no text is opened before that is known, and the same state always gives the same files.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseGatheringTests
{
    private const string TextsRead = "SELECT count(*)::text FROM public.custody_event WHERE step = 'pseudonymized_text_read'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task AskedAndCollectedMustMatch()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = await ReleaseCase.ReadyAsync(ready);
        var asked = await ReleaseCase.SelectedAsync(ready, campaign);
        await ready.EmptyAsync(0);
        Assert.Equal(OpinionOutcome.Done, await ready.IssueAsync(campaign));

        var gathering = await ReleaseCase.GatherAsync(ready, campaign, asked);

        Assert.Equal([new("items", 4, 3), new(ExportItem.Emptied, 0, 1), new(MeasurementCase.CategoryA, 2, 1)], gathering.Differences);
        Assert.Null(gathering.Content);
        Assert.Empty(gathering.Refusals);
        Assert.Equal("0", await ready.World.Content.ScalarAsync(TextsRead));
    }

    [DatabaseFact]
    public async Task RefusedSelectionOpensNoText()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = (await ready.OpenAsync()).Id;
        await ReleaseCase.ReadAllAsync(ready);
        Assert.Equal(MeasurementOutcome.Kept, await ready.MeasureAsync(campaign));
        await ready.CloseAsync(campaign);

        var gathering = await ReleaseCase.GatherAsync(ready, campaign, await ReleaseCase.SelectedAsync(ready, campaign));

        Assert.Contains(gathering.Refusals, refusal => refusal.Kind == ExportRefusalKind.WithoutOpinion);
        Assert.Null(gathering.Content);
        Assert.Empty(gathering.Differences);
        Assert.Equal("0", await ready.World.Content.ScalarAsync(TextsRead));
    }

    [DatabaseFact]
    public async Task CampaignTheDomainDoesNotHaveIsNeitherRefusedNorGathered()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = await ReleaseCase.ReadyAsync(ready);

        var gathering = await ReleaseCase.GatherAsync(ready, campaign + 1, await ReleaseCase.SelectedAsync(ready, campaign));

        Assert.Equal((null, null, 0, 0), (gathering.Content, gathering.Unread, gathering.Refusals.Count, gathering.Differences.Count));
    }

    [DatabaseFact]
    public async Task SameStateGivesTheSameBytes()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var campaign = await ReleaseCase.ReadyAsync(ready);

        var first = await ReleaseCase.FilesAsync(ready, campaign);
        var second = await ReleaseCase.FilesAsync(ready, campaign);

        Assert.Equal(first.OrderBy(file => file.Key, StringComparer.Ordinal), second.OrderBy(file => file.Key, StringComparer.Ordinal));
        Assert.Equal("8", await ready.World.Content.ScalarAsync(TextsRead));
    }
}
