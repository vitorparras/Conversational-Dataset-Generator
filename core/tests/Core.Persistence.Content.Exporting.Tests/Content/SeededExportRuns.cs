using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Tampering;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>What a production of an export needs before it: a request approved by a second person who curates, and a seal kept outside the database.</summary>
internal static class SeededExportRuns
{
    /// <summary>What makes every production here.</summary>
    public static readonly ExportRunVersions Versions = new("0.1.0", "2123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef");

    /// <summary>What every production here makes: the set of the request, and a content of its own.</summary>
    public static readonly ExportRunDigests Digests = new(_ => Digest, "1123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef");

    /// <summary>What every delivery here hands over: the set of the request, the content of the production, and a mark and an archive of its own.</summary>
    public static readonly ExportDelivery Delivery = new(_ => new ExportDeliverySet(Digest, "zqx_restrito"), "BCDFGHJKLMNP", Digests.Content, Digest);

    /// <summary>A document found in no item.</summary>
    public static readonly FoundStretch Outside = new("campanha.json", 1, 2, 4, 18, ResidueKind.Document);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Asks for an export, approves it and answers the request.</summary>
    /// <param name="world">The world.</param>
    public static async Task<long> ApprovedAsync(ContentWorld world)
    {
        var request = await AskAsync(world);
        await CheckAsync(world, request);
        var second = new CampaignAct(1, await ReversalAsks.SecondCuratorAsync(world));
        Assert.Equal(CampaignOutcome.Done, (await world.ExportDecisions.ApproveAsync(second, request, Digest, Token)).Outcome);
        return request;
    }

    /// <summary>Makes the approval of every request run out, now or after the seconds given.</summary>
    /// <param name="world">The world.</param>
    /// <param name="seconds">How long it still holds.</param>
    public static Task ExpireAsync(ContentWorld world, int seconds = 0) =>
        world.AsSuperuserInDomainAsync(
            1,
            "ALTER TABLE content.export_decision DISABLE TRIGGER USER; "
            + $"UPDATE content.export_decision SET valid_until = clock_timestamp() + make_interval(secs => {seconds}) WHERE outcome = 'approved'");

    /// <summary>Makes every change of a production wait, before the guards of the table, until the approvals have run out.</summary>
    /// <param name="world">The world.</param>
    public static Task CloseOnlyAfterTheApprovalAsync(ContentWorld world) =>
        world.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.a_zqx_waits() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN PERFORM pg_sleep_until(max(valid_until) + interval '1 millisecond') FROM content.export_decision; RETURN NEW; END $f$; "
            + "CREATE TRIGGER a_zqx_waits BEFORE UPDATE ON content.export_run FOR EACH ROW EXECUTE FUNCTION public.a_zqx_waits()");

    /// <summary>Seals the chain as it stands and records that the seal left the control of the database, and answers the last event it counts.</summary>
    /// <param name="world">The world.</param>
    /// <param name="author">The system, which sent it, or the person who kept it.</param>
    public static async Task<long> SealAsync(ContentWorld world, CustodyAuthor author)
    {
        var sealer = new ChainSealer(world.DataSource, TimeProvider.System);
        var seal = await sealer.MakeAsync(Token);
        Assert.Equal(CustodyOutcome.Appended, (await sealer.RecordAsync(seal, author, Token)).Recorded.Outcome);
        return seal.Events;
    }

    /// <summary>Sends the export to be produced, by who asked for it, and answers the production.</summary>
    /// <param name="world">The world.</param>
    /// <param name="request">The request.</param>
    public static async Task<long> SendAsync(ContentWorld world, long request)
    {
        var asked = await world.ExportRuns.AskAsync(new CampaignAct(1, Curator), request, Token);
        Assert.Equal(ExportRunAskOutcome.Asked, asked.Outcome);
        return asked.Run!.Value;
    }

    /// <summary>Asks for an export, approves it and produces it under a seal, and answers the request and its production.</summary>
    /// <param name="world">The world.</param>
    public static async Task<(long Request, long Run)> ProducedAsync(ContentWorld world)
    {
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        var run = await SendAsync(world, request);
        Assert.Equal(ExportRunOutcome.Ready, (await world.ExportRuns.ProduceAsync(1, run, Digests, Versions, Token)).Outcome);
        return (request, run);
    }

    /// <summary>Records, by who keeps the installation, that the chain was tampered with, which no domain has decided on.</summary>
    /// <param name="world">The world.</param>
    public static async Task TamperedAsync(ContentWorld world)
    {
        var administrator = (long)(await world.ScalarAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-admin', 'Administração técnica') RETURNING id"))!;
        Assert.Equal(TamperingOutcome.Recorded, await new TamperingRecords(world.DataSource, TimeProvider.System).RecordAsync(administrator, "zqx-laudo/1", Token));
    }

    /// <summary>Sends the export to be produced, has it stopped by what is found in the files of the digest given, and answers every finding kept of the request.</summary>
    /// <param name="world">The world.</param>
    /// <param name="request">The request.</param>
    /// <param name="files">The digest of the files.</param>
    /// <param name="found">What is found.</param>
    public static async Task<long[]> BlockedAsync(ContentWorld world, long request, string files, params FoundStretch[] found)
    {
        var blocked = await world.ExportRuns.BlockByResidueAsync(1, await SendAsync(world, request), files, found, Versions, Token);
        Assert.Equal((ExportRunOutcome.Blocked, ExportRunCheck.Residue), (blocked.Outcome, blocked.StoppedAt));
        return (long[])(await world.AsSuperuserInDomainAsync(1, "SELECT coalesce(array_agg(id ORDER BY id), '{}') FROM content.export_finding WHERE request_id = @request", ("request", request)))!;
    }
}
