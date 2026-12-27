using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Fixtures;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>The campaigns refuse the export of one that is not closed in the domain, and nothing of the request is kept.</summary>
[Trait("Category", "Database")]
public sealed class ExportOfACampaignNotClosedTests
{
    private const string Rows = "SELECT count(*) FROM content.export_request";
    private const string Events = "SELECT count(*) FROM public.custody_event WHERE step = 'export_requested'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task CampaignStillOpenIsNotAskedFor()
    {
        await using var world = await ContentWorld.CreateAsync();
        var draft = Draft(await OpenCampaignAsync(world));

        var asked = await world.ExportRequests.AskAsync(new CampaignAct(1, Curator), draft, Token);

        Assert.Equal((CampaignOutcome.NotClosed, 0L, 0L), (asked.Outcome, await world.AsSuperuserInDomainAsync(1, Rows), await world.ScalarAsync(Events)));
    }

    [DatabaseFact]
    public async Task CampaignOfAnotherDomainAnswersAsOneThatDoesNotExist()
    {
        await using var world = await ContentWorld.CreateAsync();
        var closed = await ClosedCampaignAsync(world);

        var ofAnother = await world.ExportRequests.AskAsync(new CampaignAct(2, Curator), Draft(closed), Token);
        var ofNone = await world.ExportRequests.AskAsync(new CampaignAct(2, Curator), Draft(closed + 1000), Token);

        Assert.Equal((CampaignOutcome.NotClosed, CampaignOutcome.NotClosed), (ofAnother.Outcome, ofNone.Outcome));
        Assert.Equal((0L, 0L), (await world.AsSuperuserInDomainAsync(1, Rows), await world.ScalarAsync(Events)));
    }
}
