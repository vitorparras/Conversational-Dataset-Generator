using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>The requests to export with no result are the queue of the check, and the list tells the result by the number of the items, except of one emptied since.</summary>
[Trait("Category", "Database")]
public sealed class ExportChecksTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OldestWithNoResultOfTheDomainComesFirstWithWhatMakesItsSet()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ClosedAsync(ready);
        var (first, second) = (await AskAsync(ready, campaign), await AskAsync(ready, campaign));

        var oldest = await OldestAsync(ready);
        var again = await OldestAsync(ready);
        var elsewhere = await ExportChecks.OldestAsync(ready.World.Content.DataSource, 2, Token);
        await CloseAsync(ready, first, new ExportCheck(ExportCheckOutcome.Unread));
        var next = await OldestAsync(ready);
        await CloseAsync(ready, second, new ExportCheck(ExportCheckOutcome.Clear));

        Assert.Equal(new ExportToCheck(first, campaign, "zqx_restrito", true, SeededExportRequests.Digest), oldest);
        Assert.Equal((oldest, null, second), (again, elsewhere, next!.Id));
        Assert.Null(await OldestAsync(ready));
    }

    [DatabaseFact]
    public async Task ListTellsTheResultOfEachRequestAndNoneBeforeIt()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var campaign = await ClosedAsync(ready);
        foreach (var outcome in new[] { ExportCheckOutcome.Clear, ExportCheckOutcome.Changed, ExportCheckOutcome.Unread })
        {
            await CloseAsync(ready, await AskAsync(ready, campaign), new ExportCheck(outcome));
        }

        _ = await AskAsync(ready, campaign);

        var listed = await ListAsync(ready);

        Assert.Equal([null, ExportCheckOutcome.Unread, ExportCheckOutcome.Changed, ExportCheckOutcome.Clear], listed.Select(request => request.Check));
        Assert.All(listed, request => Assert.Empty(request.Findings));
    }

    [DatabaseFact]
    public async Task FindingIsToldByItsItemInTheOrderGivenAndTheFirstResultStays()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var codes = await CampaignCase.ItemCodesAsync(ready.World);
        var request = await AskAsync(ready, await ClosedAsync(ready));

        await CloseAsync(ready, request, Blocked(new(codes[ready.Items[2]], ResidueKind.MapName), new(null, ResidueKind.Document), new(codes[ready.Items[0]], ResidueKind.Contact)));
        await CloseAsync(ready, request, new ExportCheck(ExportCheckOutcome.Clear));

        var listed = Assert.Single(await ListAsync(ready));
        Assert.Equal(ExportCheckOutcome.Blocked, listed.Check);
        Assert.Equal(
            [new ListedFinding(ready.Items[2], ResidueKind.MapName, false), new ListedFinding(null, ResidueKind.Document, false), new ListedFinding(ready.Items[0], ResidueKind.Contact, false)],
            listed.Findings);
    }

    [DatabaseFact]
    public async Task OneMoreThanIsShownIsKept()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var request = await AskAsync(ready, await ClosedAsync(ready));

        await CloseAsync(ready, request, Blocked([.. Enumerable.Repeat(new ExportFinding(null, ResidueKind.Contact), ExportChecks.Shown + 5)]));

        Assert.Equal(ExportChecks.Shown + 1, Assert.Single(await ListAsync(ready)).Findings.Count);
    }

    [DatabaseFact]
    public async Task FindingOfAProductionIsToldOnceByItsItemUpToOneMoreThanIsShown()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var codes = await CampaignCase.ItemCodesAsync(ready.World);
        var code = codes[ready.Items[1]];
        ExportFinding[] found = [new(code, ResidueKind.Contact), new(code, ResidueKind.Contact), new(null, ResidueKind.Document), new("ZQXNONE", ResidueKind.MapName)];
        var source = ready.World.Content.DataSource;

        var listed = await ExportChecks.ListAsync(source, 1, found, Token);
        var elsewhere = await ExportChecks.ListAsync(source, 2, [found[0]], Token);
        var many = await ExportChecks.ListAsync(source, 1, Enumerable.Range(0, ExportChecks.Shown + 5).Select(at => new ExportFinding($"ZQX{at}", ResidueKind.Contact)), Token);

        Assert.Equal([new(ready.Items[1], ResidueKind.Contact, false), new(null, ResidueKind.Document, false), new(null, ResidueKind.MapName, false)], listed);
        Assert.Equal((new ListedFinding(null, ResidueKind.Contact, false), ExportChecks.Shown + 1), (Assert.Single(elsewhere), many.Count));
    }

    [DatabaseFact]
    public async Task ItemEmptiedAfterTheCheckIsNoLongerTold()
    {
        await using var ready = await MeasurementCase.CreateAsync();
        var codes = await CampaignCase.ItemCodesAsync(ready.World);
        var request = await AskAsync(ready, await ClosedAsync(ready));
        await CloseAsync(ready, request, Blocked(new(codes[ready.Items[0]], ResidueKind.Document), new(codes[ready.Items[1]], ResidueKind.Contact)));

        await ready.EmptyAsync(0);

        var listed = Assert.Single(await ListAsync(ready));
        Assert.Equal([new ListedFinding(null, ResidueKind.Document, true), new ListedFinding(ready.Items[1], ResidueKind.Contact, false)], listed.Findings);
    }

    private static ExportCheck Blocked(params ExportFinding[] findings) => new(ExportCheckOutcome.Blocked) { Findings = findings };

    private static async Task<long> ClosedAsync(MeasurementCase ready)
    {
        var campaign = (await ready.OpenAsync()).Id;
        await ready.CloseAsync(campaign);
        return campaign;
    }

    private static async Task<long> AskAsync(MeasurementCase ready, long campaign)
    {
        var asked = await ready.World.Content.ExportRequests.AskAsync(new CampaignAct(1, ready.World.Curator), SeededExportRequests.Draft(campaign), Token);
        Assert.Equal(CampaignOutcome.Done, asked.Outcome);
        return (long)(await ready.World.Content.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.export_request"))!;
    }

    private static Task<ExportToCheck?> OldestAsync(MeasurementCase ready) => ExportChecks.OldestAsync(ready.World.Content.DataSource, 1, Token);

    private static Task CloseAsync(MeasurementCase ready, long request, ExportCheck check) => ExportChecks.CloseAsync(ready.World.Content.DataSource, 1, request, check, Token);

    private static async Task<IReadOnlyList<AskedExport>> ListAsync(MeasurementCase ready) =>
        (await ExportListing.RequestsAsync(ready.World.Content.DataSource, new CampaignAct(1, ready.World.Curator), 1, Token)).Requests;
}
