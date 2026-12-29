using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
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
        Assert.Equal((12, true), (Assert.Single(second.Requests).Totals.Items, second.Requests[0].Id < first.Requests[^1].Id));
        foreach (var act in new[] { new CampaignAct(1, 1), new CampaignAct(2, Curator) })
        {
            var hidden = await ListAsync(world, act, 1);
            Assert.Equal((0, 0), (hidden.Requests.Count, hidden.Total));
        }
    }

    [DatabaseFact]
    public async Task ClosedCampaignIsFoundByItsNumberAfterAnotherClosedAndNeverWhileOpen()
    {
        await using var world = await ContentWorld.CreateAsync();
        var first = await ClosedCampaignAsync(world);
        await SeededCampaigns.CoverAsync(world.Database.AppConnectionString, 1);
        var second = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!;
        var open = await ExportListing.ClosedAsync(world.DataSource, 1, second, Token);
        await SeededCampaigns.CloseAsync(world.Database.AppConnectionString, 1);

        var last = await ExportListing.LastClosedAsync(world.DataSource, 1, Token);
        var asked = await ExportListing.ClosedAsync(world.DataSource, 1, first, Token);

        Assert.Null(open);
        Assert.Equal((second, first), (last!.Id, asked!.Id));
        Assert.Null(await ExportListing.ClosedAsync(world.DataSource, 2, first, Token));
    }

    [DatabaseFact]
    public async Task RequestsToDecideAreTheOldestOfOthersThatNobodyDecidedAndOnlyToWhoCuratesTheDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var refused = await AskAsync(world);
        var draft = Draft((long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!);
        for (var asked = 0; asked <= ExportPage.Size; asked++)
        {
            Assert.Equal(CampaignOutcome.Done, (await world.ExportRequests.AskAsync(new CampaignAct(1, Curator), draft, Token)).Outcome);
        }

        var other = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world));
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.RefuseAsync(other, refused, ExportRefusalReason.Other, Token)).Outcome);

        var toDecide = await ExportListing.ToDecideAsync(world.DataSource, other, Token);

        Assert.Equal((ExportPage.Size, ExportPage.Size + 1), (toDecide.Requests.Count, toDecide.Total));
        Assert.Equal(Enumerable.Range(1, ExportPage.Size).Select(place => refused + place), toDecide.Requests.Select(request => request.Id));
        foreach (var act in new[] { new CampaignAct(1, Curator), new CampaignAct(1, 1), new CampaignAct(2, other.PersonId) })
        {
            var hidden = await ExportListing.ToDecideAsync(world.DataSource, act, Token);
            Assert.Equal((0, 0), (hidden.Requests.Count, hidden.Total));
        }
    }

    private static Task<ExportPage> ListAsync(ContentWorld world, CampaignAct act, int page) => ExportListing.RequestsAsync(world.DataSource, act, new ExportFilter(), page, Token);
}
