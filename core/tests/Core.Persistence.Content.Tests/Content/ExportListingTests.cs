using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Fixtures;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>The campaign that can be asked for is the last one closed, and the list of the requests is of who curates the domain.</summary>
[Trait("Category", "Database")]
public sealed class ExportListingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CampaignStillOpenIsNotFoundAndOnceClosedItIsOnlyInItsDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var campaign = await OpenCampaignAsync(world);
        var open = await ExportListing.LastClosedAsync(world.DataSource, 1, Token);
        await SeededCampaigns.CloseAsync(world.Database.AppConnectionString, 1);

        var closed = await ExportListing.LastClosedAsync(world.DataSource, 1, Token);

        Assert.Null(open);
        Assert.Equal((campaign, 1, SeededAnnotations.Version, true), (closed!.Id, closed.Number, closed.TaxonomyVersion, closed.IsLast));
        Assert.Null(await ExportListing.LastClosedAsync(world.DataSource, 2, Token));
    }

    [DatabaseFact]
    public async Task CampaignOpenedAfterLeavesTheClosedOneFoundAndNoLongerTheLast()
    {
        await using var world = await ContentWorld.CreateAsync();
        var campaign = await ClosedCampaignAsync(world);
        await SeededCampaigns.CoverAsync(world.Database.AppConnectionString, 1);

        var closed = await ExportListing.LastClosedAsync(world.DataSource, 1, Token);

        Assert.Equal((campaign, false), (closed!.Id, closed.IsLast));
    }

    [DatabaseFact]
    public async Task RequestsAreListedNewestFirstPageByPageAndOnlyToWhoCuratesTheDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var draft = Draft(await ClosedCampaignAsync(world));
        for (var asked = 0; asked <= ExportPage.Size; asked++)
        {
            Assert.Equal(CampaignOutcome.Done, (await world.ExportRequests.AskAsync(new CampaignAct(1, Curator), draft, Token)).Outcome);
        }

        var first = await ListAsync(world, new CampaignAct(1, Curator), 1);
        var second = await ListAsync(world, new CampaignAct(1, Curator), 2);

        Assert.Equal((ExportPage.Size, ExportPage.Size + 1), (first.Requests.Count, first.Total));
        Assert.Equal(first.Requests.OrderByDescending(request => request.Id), first.Requests);
        Assert.Equal((12, true), (Assert.Single(second.Requests).Items, second.Requests[0].Id < first.Requests[^1].Id));
        foreach (var act in new[] { new CampaignAct(1, 1), new CampaignAct(2, Curator) })
        {
            var hidden = await ListAsync(world, act, 1);
            Assert.Equal((0, 0), (hidden.Requests.Count, hidden.Total));
        }
    }

    private static Task<ExportPage> ListAsync(ContentWorld world, CampaignAct act, int page) => ExportListing.RequestsAsync(world.DataSource, act, page, Token);
}
