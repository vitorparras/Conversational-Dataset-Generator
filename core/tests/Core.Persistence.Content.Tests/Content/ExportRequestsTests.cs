using System.Text;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>The request to export is kept sealed where it must be and with its event, asked for by who curates the domain and only of a campaign closed in it.</summary>
[Trait("Category", "Database")]
public sealed class ExportRequestsTests
{
    private const string Recipient = "zqx-quem-recebe";
    private const string Contract = "zqx-referencia";
    private const string Rows = "SELECT count(*) FROM content.export_request";
    private const string Events = "SELECT count(*) FROM public.custody_event WHERE step = 'export_requested'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RecipientIsSealed()
    {
        await using var world = await ContentWorld.CreateAsync();

        var request = await AskAsync(world, Recipient, Contract);

        var row = Assert.IsType<string>(await world.AsSuperuserInDomainAsync(1, "SELECT to_jsonb(t)::text FROM content.export_request t WHERE id = @id", ("id", request)));
        Assert.DoesNotContain(HexOf(Recipient), row, StringComparison.Ordinal);
        Assert.DoesNotContain(HexOf(Contract), row, StringComparison.Ordinal);
        Assert.DoesNotContain(Recipient, row, StringComparison.Ordinal);
        Assert.DoesNotContain(Contract, row, StringComparison.Ordinal);
        Assert.Equal(
            (Recipient, Contract),
            (await OpenAsync(world, world.Content, ContentColumns.ExportRecipient, request), await OpenAsync(world, world.Content, ContentColumns.ExportContract, request)));
    }

    [DatabaseFact]
    public async Task RequestKeepsWhatWasAskedAndCounted()
    {
        await using var world = await ContentWorld.CreateAsync();
        const string Kept = "SELECT concat_ws('|', condition, leaves_out, selection_digest, counts, requested_by, requested_at > now() - interval '1 hour') FROM content.export_request";

        _ = await AskAsync(world);

        Assert.Equal(
            $$$"""zqx_restrito|t|{{{Digest}}}|{"items":12,"leftOut":{"zqx-sem-anotacao":2,"zqx-restrito":3},"categories":{"zqx-cat-a":7,"zqx-eixo/alto":5},"floors":{"largestRatio":1.4}}|3|t""",
            await world.AsSuperuserInDomainAsync(1, Kept));
    }

    [DatabaseFact]
    public async Task ChainCarriesNoRecipient()
    {
        await using var world = await ContentWorld.CreateAsync();

        var request = await AskAsync(world, Recipient, Contract);

        var campaign = await world.AsSuperuserInDomainAsync(1, "SELECT campaign_id FROM content.export_request");
        var written = Assert.IsType<string>(await world.ScalarAsync(
            "SELECT concat_ws('|', actor_person_id, item_kind, item_id, reason, reference) FROM public.custody_event WHERE step = 'export_requested'"));
        Assert.Equal($"3|export_request|{request}|administrative_act|campanha={campaign};itens=12;fora=5;conjunto={Digest}", written);
        Assert.Equal(
            0L,
            await world.ScalarAsync(
                "SELECT count(*) FROM public.custody_event e WHERE to_jsonb(e)::text LIKE '%' || @recipient || '%' OR to_jsonb(e)::text LIKE '%' || @contract || '%'",
                ("recipient", Recipient), ("contract", Contract)));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.export_request SET domain_id = 2")]
    [InlineData("UPDATE content.export_request SET campaign_id = campaign_id + 1")]
    [InlineData("UPDATE content.export_request SET condition = 'zqx_outra'")]
    [InlineData("UPDATE content.export_request SET leaves_out = false")]
    [InlineData("UPDATE content.export_request SET selection_digest = repeat('b', 64)")]
    [InlineData("UPDATE content.export_request SET counts = '{}'")]
    [InlineData("UPDATE content.export_request SET recipient = '\\x01'::bytea")]
    [InlineData("UPDATE content.export_request SET contract = '\\x01'::bytea")]
    [InlineData("UPDATE content.export_request SET requested_by = 1")]
    [InlineData("UPDATE content.export_request SET requested_at = now()")]
    [InlineData("DELETE FROM content.export_request")]
    [InlineData("TRUNCATE content.export_request CASCADE")]
    public async Task RequestNeverChanges(string statement)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal((CustodyStatements.BatchSqlState, "export_request", 1L), (refused.SqlState, refused.TableName, await world.AsSuperuserInDomainAsync(1, Rows)));
    }

    [DatabaseFact]
    public async Task KeyIsWrappedAgainOnlyWithTheEventOfTheRotationOrOfTheRewrap()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "UPDATE content.export_request SET dek_wrapped = '\\x01'::bytea"));

        Assert.Equal(CustodyStatements.WithoutEventSqlState, refused.SqlState);
    }

    [DatabaseFact]
    public async Task OnlyWhoCuratesAsks()
    {
        await using var world = await ContentWorld.CreateAsync();
        var draft = Draft(await ClosedCampaignAsync(world));

        var asked = await world.ExportRequests.AskAsync(new CampaignAct(1, 1), draft, Token);

        Assert.Equal((CampaignOutcome.NotCuration, 0L, 0L), (asked.Outcome, await world.AsSuperuserInDomainAsync(1, Rows), await world.ScalarAsync(Events)));
    }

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

    [DatabaseTheory]
    [InlineData("40001", CustodyOutcome.Conflict)]
    [InlineData("CE002", CustodyOutcome.ChainBroken)]
    public async Task RequestWhoseEventIsRefusedAtTheCommitIsNotKept(string sqlState, CustodyOutcome refusal)
    {
        await using var world = await ContentWorld.CreateAsync();
        var draft = Draft(await ClosedCampaignAsync(world));
        await ReversalReveals.RefuseAtTheCommitAsync(world, "export_requested", sqlState);

        var asked = await world.ExportRequests.AskAsync(new CampaignAct(1, Curator), draft, Token);

        Assert.Equal((CampaignOutcome.NotRecorded, refusal, 0L), (asked.Outcome, asked.Refusal?.Outcome, await world.AsSuperuserInDomainAsync(1, Rows)));
    }

    // Only the refusal of the campaign still open has an answer of its own: any other is a defect, and must not be told as that one.
    [DatabaseTheory]
    [InlineData("zqx", "zqx_restrito")]
    [InlineData(Digest, "Zqx Restrito")]
    public async Task RefusalOfTheDatabaseForAnotherReasonIsThrown(string digest, string condition)
    {
        await using var world = await ContentWorld.CreateAsync();
        var draft = Draft(await ClosedCampaignAsync(world)) with { Digest = digest, Condition = condition };

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.ExportRequests.AskAsync(new CampaignAct(1, Curator), draft, Token));

        Assert.Equal((PostgresErrorCodes.CheckViolation, 0L, 0L), (refused.SqlState, await world.AsSuperuserInDomainAsync(1, Rows), await world.ScalarAsync(Events)));
    }

    [DatabaseFact]
    public async Task OnlyWhoCuratesReadsARequest()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);

        Assert.Equal(
            (1L, 0L, 0L),
            (await world.InDomainAsync(ContentActor.Person(Curator), 1, Rows), await world.InDomainAsync(ContentActor.Person(1), 1, Rows), await world.InDomainAsync(ContentActor.Person(Curator), 2, Rows)));
    }

    private static string HexOf(string text) => Convert.ToHexStringLower(Encoding.UTF8.GetBytes(text));
}
