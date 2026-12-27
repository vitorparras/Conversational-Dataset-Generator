using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>The table refuses by itself what the application would not write: a request of who does not curate, in the name of another, without its own event or with a text in what stays in clear.</summary>
[Trait("Category", "Database")]
public sealed class ExportRequestTableTests
{
    private const string Insert =
        "INSERT INTO content.export_request (domain_id, campaign_id, condition, leaves_out, selection_digest, counts, recipient, contract, dek_epoch, dek_wrapped, requested_by) "
        + "VALUES (1, @campaign, @condition, false, @digest, @counts, '\\x00'::bytea, '\\x00'::bytea, 1, '\\x00'::bytea, @person)";

    private const string WithEvent =
        Insert + "; INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT @author, false, 'export_request', id, 'export_requested', 'administrative_act', @reference FROM content.export_request";

    [DatabaseTheory]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(1, 3)]
    public async Task RequestIsOfWhoCuratesInTheirOwnName(long declared, long written)
    {
        await using var world = await ContentWorld.CreateAsync();
        var values = Values(await ClosedCampaignAsync(world)) with { Person = written };

        var refused = await RefusedAsync(world, ContentActor.Person(declared), Insert, values);

        Assert.Equal((CustodyStatements.ReversalSqlState, "export_request_by_the_curation"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task RequestWrittenByTheSystemIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await RefusedAsync(world, ContentActor.Of(SystemWork.GuaranteeCheck), Insert, Values(await ClosedCampaignAsync(world)));

        Assert.Equal((CustodyStatements.ReversalSqlState, "export_request_by_the_curation"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task DescriptionOfTheTableSaysWhyThePurposeIsTheOneOfTheRawText()
    {
        await using var world = await ContentWorld.CreateAsync();

        var description = (string?)await world.ScalarAsync("SELECT pg_catalog.obj_description('content.export_request'::regclass, 'pg_class')");

        Assert.Contains("under the purpose of the raw text because the purposes are a closed list", description, StringComparison.Ordinal);
    }

    [DatabaseTheory]
    [InlineData("Restrito a zqx", null, null, "export_request_condition")]
    [InlineData(null, "zqx-destino", null, "export_request_digest_form")]
    [InlineData(null, null, "{\"recipient\":\"zqx destino\"}", "export_request_counts_form")]
    [InlineData(null, null, "zqx-destino", "export_request_counts_form")]
    public async Task WhatStaysInClearHoldsNoText(string? condition, string? digest, string? counts, string constraint)
    {
        await using var world = await ContentWorld.CreateAsync();
        var values = Values(await ClosedCampaignAsync(world));

        var refused = await RefusedAsync(
            world, ContentActor.Person(Curator), Insert, values with { Condition = condition ?? values.Condition, Digest = digest ?? values.Digest, Counts = counts ?? values.Counts });

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task RequestWithoutItsEventIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await RefusedAsync(world, ContentActor.Person(Curator), Insert, Values(await ClosedCampaignAsync(world)));

        Assert.Equal(CustodyStatements.WithoutEventSqlState, refused.SqlState);
    }

    [DatabaseTheory]
    [InlineData(1, Digest)]
    [InlineData(0, "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789")]
    public async Task RequestWithTheEventOfAnotherCampaignOrOfAnotherSetIsRefused(int further, string digest)
    {
        await using var world = await ContentWorld.CreateAsync();
        var values = Values(await ClosedCampaignAsync(world));

        var refused = await RefusedAsync(world, ContentActor.Person(Curator), WithEvent, values with { Reference = ReferenceOf(values.Campaign + further, digest) });

        Assert.Equal(CustodyStatements.WithoutEventSqlState, refused.SqlState);
    }

    [DatabaseFact]
    public async Task RequestWithTheEventOfAnotherPersonIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var values = Values(await ClosedCampaignAsync(world));

        var refused = await RefusedAsync(world, ContentActor.Person(Curator), WithEvent, values with { Author = 1 });

        Assert.Equal(CustodyStatements.WithoutEventSqlState, refused.SqlState);
    }

    [DatabaseFact]
    public async Task RequestOfACampaignStillOpenIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await RefusedAsync(world, ContentActor.Person(Curator), Insert, Values(await OpenCampaignAsync(world)));

        Assert.Equal((CustodyStatements.BatchSqlState, "export_request_of_closed_campaign"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task RequestWithItsOwnEventIsTaken()
    {
        await using var world = await ContentWorld.CreateAsync();
        var values = Values(await ClosedCampaignAsync(world));

        _ = await WriteAsync(world, ContentActor.Person(Curator), WithEvent, values);

        Assert.Equal(1L, await world.AsSuperuserInDomainAsync(1, "SELECT count(*) FROM content.export_request"));
    }

    private static Row Values(long campaign) => new(campaign, "zqx_restrito", Digest, "{}", Curator, Curator, ReferenceOf(campaign, Digest));

    private static string ReferenceOf(long campaign, string digest) => string.Create(CultureInfo.InvariantCulture, $"campanha={campaign};itens=1;fora=0;conjunto={digest}");

    private static Task<PostgresException> RefusedAsync(ContentWorld world, ContentActor actor, string statement, Row row) =>
        Assert.ThrowsAsync<PostgresException>(() => WriteAsync(world, actor, statement, row));

    private static Task<object?> WriteAsync(ContentWorld world, ContentActor actor, string statement, Row row) =>
        world.InDomainAsync(
            actor, 1, statement, ("campaign", row.Campaign), ("condition", row.Condition), ("digest", row.Digest), ("counts", row.Counts), ("person", row.Person), ("author", row.Author), ("reference", row.Reference));

    private sealed record Row(long Campaign, string Condition, string Digest, string Counts, long Person, long Author, string Reference);
}
