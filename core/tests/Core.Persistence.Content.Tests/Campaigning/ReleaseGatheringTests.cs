using System.Globalization;
using Core.Export;
using Core.Ingestion.Contracts.Dating;
using Core.Persistence.Content;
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

    [DatabaseFact]
    public async Task TwoExportsMoveTheSameMomentAlike()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        await SayAsync(ready);
        var campaign = await ReleaseCase.ReadyAsync(ready);
        var shifts = ready.World.Content.DateShifts;
        _ = await shifts.EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), 1, Token);

        var moved = new List<IReadOnlyList<string?>>();
        foreach (var _ in Enumerable.Range(0, 2))
        {
            var shift = (await shifts.ReadAsync(ContentActor.Of(SystemWork.Assignment), 1, Token))?.Shift;
            moved.Add(MomentsOf(await ReleaseCase.FilesAsync(ready, campaign, Assert.IsType<DateShift>(shift).Days)));
        }

        Assert.Equal(4, moved[0].Count);
        Assert.DoesNotContain(null, moved[0]);
        Assert.Equal(moved[0], moved[1]);
    }

    [DatabaseFact]
    public async Task NoMomentLeavesUnmoved()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var said = await SayAsync(ready);
        var campaign = await ReleaseCase.ReadyAsync(ready);

        var files = await ReleaseCase.FilesAsync(ready, campaign);

        var expected = said.Select(moment => moment.AddDays(ReleaseCase.Days).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        Assert.Equal(expected, MomentsOf(files).Order(StringComparer.Ordinal));
        Assert.All(files.Values, text => Assert.All(said, moment => Assert.DoesNotContain(moment.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), text, StringComparison.Ordinal)));
    }

    /// <summary>Gives each item of the case a moment, a day after the one before, which only the superuser can with the guards of the table set aside.</summary>
    private static async Task<IReadOnlyList<DateTimeOffset>> SayAsync(MeasurementCase ready)
    {
        DateTimeOffset[] said = [.. ready.Items.Select((_, index) => new DateTimeOffset(2026, 1, 2 + index, 3, 4, 5, TimeSpan.Zero))];
        foreach (var (item, moment) in ready.Items.Zip(said))
        {
            _ = await ready.World.Content.AsSuperuserAsync(
                "ALTER TABLE content.item_text DISABLE TRIGGER USER; UPDATE content.item_text SET position = 0, said_at = @said WHERE id = @item; ALTER TABLE content.item_text ENABLE TRIGGER USER",
                ("said", moment),
                ("item", item));
        }

        return said;
    }

    private static IReadOnlyList<string?> MomentsOf(IReadOnlyDictionary<string, string> files) => [.. ReleaseCase.LinesOf(files, "itens.jsonl").Select(line => (string?)line["instante"])];
}
