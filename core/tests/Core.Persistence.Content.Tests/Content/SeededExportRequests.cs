using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>Requests to export asked for through the path of the application, by who curates, of a campaign seeded closed in the first domain.</summary>
internal static class SeededExportRequests
{
    /// <summary>Who curates the domains of the world.</summary>
    public const long Curator = 3;

    /// <summary>The digest every draft here has.</summary>
    public const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    /// <summary>A request of the campaign, with counts of its own.</summary>
    /// <param name="campaign">The campaign.</param>
    /// <param name="recipient">Who receives it.</param>
    /// <param name="contract">The reference of the contract.</param>
    public static ExportRequestDraft Draft(long campaign, string recipient = "zqx-destino", string contract = "zqx-contrato") =>
        new()
        {
            Campaign = campaign,
            Condition = "zqx_restrito",
            LeavesOut = true,
            Digest = Digest,
            Recipient = recipient,
            Contract = contract,
            Counts = new ExportRequestCounts
            {
                Items = 12,
                LeftOut = new Dictionary<string, int> { ["zqx-sem-anotacao"] = 2, ["zqx-restrito"] = 3 },
                Categories = new Dictionary<string, int> { ["zqx-cat-a"] = 7, ["zqx-eixo/alto"] = 5 },
                Floors = new Dictionary<string, decimal> { ["largestRatio"] = 1.4m },
            },
        };

    /// <summary>Opens a campaign in the first domain and answers its identifier.</summary>
    /// <param name="world">The world.</param>
    public static async Task<long> OpenCampaignAsync(ContentWorld world)
    {
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await SeededCampaigns.CoverAsync(world.Database.AppConnectionString, 1);
        return (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!;
    }

    /// <summary>Opens a campaign in the first domain, closes it and answers its identifier.</summary>
    /// <param name="world">The world.</param>
    public static async Task<long> ClosedCampaignAsync(ContentWorld world)
    {
        var campaign = await OpenCampaignAsync(world);
        await SeededCampaigns.CloseAsync(world.Database.AppConnectionString, 1);
        return campaign;
    }

    /// <summary>Asks for the export of a campaign closed for it, and answers the identifier of the request.</summary>
    /// <param name="world">The world.</param>
    /// <param name="recipient">Who receives it.</param>
    /// <param name="contract">The reference of the contract.</param>
    public static async Task<long> AskAsync(ContentWorld world, string recipient = "zqx-destino", string contract = "zqx-contrato") =>
        await AskOfAsync(world, await ClosedCampaignAsync(world), recipient, contract);

    /// <summary>Asks for the export of a campaign already closed, and answers the identifier of the request.</summary>
    /// <param name="world">The world.</param>
    /// <param name="campaign">The campaign.</param>
    /// <param name="recipient">Who receives it.</param>
    /// <param name="contract">The reference of the contract.</param>
    public static async Task<long> AskOfAsync(ContentWorld world, long campaign, string recipient = "zqx-destino", string contract = "zqx-contrato")
    {
        var draft = Draft(campaign, recipient, contract);
        Assert.Equal(CampaignOutcome.Done, (await world.ExportRequests.AskAsync(new CampaignAct(1, Curator), draft, TestContext.Current.CancellationToken)).Outcome);
        return (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.export_request"))!;
    }

    /// <summary>Writes how the check of the request ended, as the system does; the one that stops the production has a finding.</summary>
    /// <param name="world">The world.</param>
    /// <param name="request">The request.</param>
    /// <param name="outcome">The end of the check.</param>
    public static Task CheckAsync(ContentWorld world, long request, ExportCheckOutcome outcome = ExportCheckOutcome.Clear) =>
        ExportChecks.CloseAsync(
            world.DataSource,
            1,
            request,
            new ExportCheck(outcome) { Findings = outcome == ExportCheckOutcome.Blocked ? [new ExportFinding(null, ResidueKind.Document)] : [] },
            TestContext.Current.CancellationToken);

    /// <summary>What a sealed column of the request says, opened with the content given.</summary>
    /// <param name="world">The world.</param>
    /// <param name="content">What opens it.</param>
    /// <param name="column">The column.</param>
    /// <param name="request">The request.</param>
    public static async Task<string> OpenAsync(ContentWorld world, ProtectedContent content, ProtectedColumn column, long request)
    {
        // nosemgrep: sql-concatenation-csharp interpolates the name of a column fixed by the calling test, never input.
        var stored = (byte[])(await world.AsSuperuserInDomainAsync(1, $"SELECT {column.Name} FROM content.export_request WHERE id = @id", ("id", request)))!;
        var epoch = (int)(await world.AsSuperuserInDomainAsync(1, "SELECT dek_epoch FROM content.export_request WHERE id = @id", ("id", request)))!;
        var wrapped = (byte[])(await world.AsSuperuserInDomainAsync(1, "SELECT dek_wrapped FROM content.export_request WHERE id = @id", ("id", request)))!;
        return content.Open(column, 1, stored, new ContentKey(epoch, wrapped));
    }
}
