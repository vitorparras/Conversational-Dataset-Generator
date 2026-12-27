using Core.Persistence.Content;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>The table takes the result of the check of a request once, from the system, and nothing else of the request changes nor goes.</summary>
[Trait("Category", "Database")]
public sealed class ExportRequestCheckTests
{
    private const string Clear = "UPDATE content.export_request SET check_outcome = 'clear'";
    private const string Blocked = "UPDATE content.export_request SET check_outcome = 'blocked', check_findings = ";
    private const string Kept = "SELECT concat_ws('|', check_outcome, check_findings) FROM content.export_request";

    private static readonly ContentActor System = ContentActor.Of(SystemWork.Assignment);

    [DatabaseTheory]
    [InlineData(Clear, "clear")]
    [InlineData("UPDATE content.export_request SET check_outcome = 'changed'", "changed")]
    [InlineData("UPDATE content.export_request SET check_outcome = 'unread'", "unread")]
    [InlineData(Blocked + "'12:document,:contact,7:map_name'", "blocked|12:document,:contact,7:map_name")]
    public async Task ResultIsWrittenByTheSystemWhereThereWasNone(string statement, string kept)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);
        var before = await world.AsSuperuserInDomainAsync(1, Kept);

        _ = await world.InDomainAsync(System, 1, statement);

        Assert.Equal((string.Empty, kept), (before, await world.AsSuperuserInDomainAsync(1, Kept)));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.export_request SET check_outcome = 'unread'")]
    [InlineData("UPDATE content.export_request SET check_outcome = NULL")]
    [InlineData(Blocked + "'12:document'")]
    public async Task ResultWrittenIsNeitherChangedNorTakenAway(string statement)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);
        _ = await world.InDomainAsync(System, 1, Clear);

        var refused = await RefusedAsync(world, System, statement);

        Assert.Equal((CustodyStatements.BatchSqlState, "export_request_check_once"), (refused.SqlState, refused.ConstraintName));
        Assert.Equal("clear", await world.AsSuperuserInDomainAsync(1, Kept));
    }

    [DatabaseFact]
    public async Task PersonDoesNotWriteTheResult()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);

        var refused = await RefusedAsync(world, ContentActor.Person(Curator), Clear);

        Assert.Equal((CustodyStatements.BatchSqlState, "export_request_check_once"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("dek_epoch = dek_epoch + 1")]
    [InlineData("dek_wrapped = '\\x01'::bytea")]
    public async Task ResultIsNotWrittenTogetherWithTheKey(string key)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);

        var refused = await RefusedAsync(world, System, $"{Clear}, {key}");

        Assert.Equal((CustodyStatements.BatchSqlState, "export_request_check_once"), (refused.SqlState, refused.ConstraintName));
    }

    // The owner of the table meets no grant, so what refuses here is the table itself.
    [DatabaseTheory]
    [InlineData("UPDATE content.export_request SET condition = 'zqx_outra'")]
    [InlineData("UPDATE content.export_request SET leaves_out = NOT leaves_out")]
    [InlineData("UPDATE content.export_request SET selection_digest = repeat('b', 64)")]
    [InlineData("UPDATE content.export_request SET counts = '{}'")]
    [InlineData("UPDATE content.export_request SET recipient = '\\x01'::bytea")]
    [InlineData("UPDATE content.export_request SET contract = '\\x01'::bytea")]
    [InlineData("UPDATE content.export_request SET requested_by = 1")]
    [InlineData("UPDATE content.export_request SET requested_at = requested_at + interval '1 day'")]
    [InlineData(Clear + ", condition = 'zqx_outra'")]
    [InlineData("DELETE FROM content.export_request")]
    public async Task NothingElseOfTheRequestChangesNorGoes(string statement)
    {
        const string Rows = "SELECT string_agg(to_jsonb(t)::text, ',') FROM content.export_request t";
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);
        var before = await world.AsSuperuserInDomainAsync(1, Rows);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal((CustodyStatements.BatchSqlState, null), (refused.SqlState, refused.ConstraintName));
        Assert.Equal(before, await world.AsSuperuserInDomainAsync(1, Rows));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.export_request SET check_outcome = 'zqx'", "export_request_check_outcome_listed")]
    [InlineData(Blocked + "NULL", "export_request_check_whole")]
    [InlineData(Clear + ", check_findings = '12:document'", "export_request_check_whole")]
    [InlineData(Blocked + "'12:zqx'", "export_request_check_findings_form")]
    [InlineData(Blocked + "'zqx:document'", "export_request_check_findings_form")]
    [InlineData(Blocked + "'1:contact' || repeat(',1:contact', 21)", "export_request_check_findings_form")]
    public async Task ResultHoldsNoTextAndNoMoreThanIsShown(string statement, string constraint)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);

        var refused = await RefusedAsync(world, System, statement);

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task OtherDomainWritesNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);

        _ = await world.InDomainAsync(System, 2, Clear);

        Assert.Equal(string.Empty, await world.AsSuperuserInDomainAsync(1, Kept));
    }

    [DatabaseFact]
    public async Task RequestIsNotAskedForWithAResult()
    {
        await using var world = await ContentWorld.CreateAsync();

        var granted = await world.ScalarAsync(
            "SELECT string_agg(has_column_privilege('app', 'content.export_request', name, 'INSERT') || '|' || has_column_privilege('app', 'content.export_request', name, 'UPDATE'), ',') "
            + "FROM unnest(ARRAY['check_outcome', 'check_findings']) name");

        Assert.Equal("false|true,false|true", granted);
    }

    private static Task<PostgresException> RefusedAsync(ContentWorld world, ContentActor actor, string statement) =>
        Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(actor, 1, statement));
}
