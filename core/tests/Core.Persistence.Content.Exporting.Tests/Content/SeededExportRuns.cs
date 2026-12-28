using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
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
}
