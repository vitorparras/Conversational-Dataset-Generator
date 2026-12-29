using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>The table refuses by itself what the application would not write: the production of who did not ask, without an approval, closed by a person, without a seal or its own event, and any change after it closed.</summary>
[Trait("Category", "Database")]
public sealed class ExportRunTableTests
{
    private const string Insert = "INSERT INTO content.export_run (domain_id, request_id, asked_by) VALUES (@domain, @request, @person)";

    private const string Table = "content.export_run";

    private const string Close =
        "UPDATE content.export_run SET state = @state, stopped_at = nullif(@stopped, 0), content_digest = nullif(@content, ''), core_version = @core, sanitization_version = @sanitization";

    private const string WithEvent =
        Close + "; INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT true, 'export_request', @about, @step, 'administrative_act', replace(public.export_run_reference(r), @told, @said) FROM content.export_run r";

    // What the closing would say, recorded before it.
    private const string EventAlone =
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT true, 'export_request', @about, @step, 'administrative_act', public.export_run_reference(jsonb_populate_record(r, jsonb_build_object('state', @state, "
        + "'content_digest', @content, 'core_version', @core, 'sanitization_version', @sanitization, 'seal_sequence', public.export_accepted_seal(@about)))) FROM content.export_run r";

    private static readonly ContentActor Conductor = ContentActor.Of(SystemWork.Assignment);

    [DatabaseFact]
    public async Task DatabaseTakesTheProductionOnlyFromWhoAskedInTheirOwnName()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approver = await world.PersonAsync("zqx-curator-2");

        PostgresException[] refused =
        [
            await RefusedInsertAsync(world, ContentActor.Person(approver), request, approver),
            await RefusedInsertAsync(world, ContentActor.Person(approver), request, Curator),
            await RefusedInsertAsync(world, Conductor, request, Curator),
            await RefusedInsertAsync(world, ContentActor.Person(Curator), request + 1000, Curator),
        ];

        Assert.All(refused, one => Assert.Equal((CustodyStatements.ReversalSqlState, "export_run_by_who_asked", Table), (one.SqlState, one.ConstraintName, TableOf(one))));
    }

    [DatabaseFact]
    public async Task DatabaseTakesTheProductionOnlyWhileTheApprovalHolds()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        await ExpireAsync(world);

        var refused = await RefusedInsertAsync(world, ContentActor.Person(Curator), request, Curator);

        Assert.Equal((CustodyStatements.ReversalSqlState, "export_run_approved", Table), (refused.SqlState, refused.ConstraintName, TableOf(refused)));
    }

    [DatabaseFact]
    public async Task MomentsAndTheSealAreNotTheApplicationsToWrite()
    {
        await using var world = await ContentWorld.CreateAsync();

        Assert.Equal(
            "started_at=false/false,ended_at=false/false,seal_sequence=false/false,state=false/true",
            await world.ScalarAsync(
                "SELECT string_agg(name || '=' || has_column_privilege('app', 'content.export_run', name, 'INSERT') || '/' || has_column_privilege('app', 'content.export_run', name, 'UPDATE'), ',') "
                + "FROM unnest(ARRAY['started_at', 'ended_at', 'seal_sequence', 'state']) name"));
    }

    [DatabaseFact]
    public async Task PersonDoesNotCloseAProduction()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await SealedAsync(world);

        var refused = await RefusedAsync(world, ContentActor.Person(Curator), WithEvent, row);

        Assert.Equal((CustodyStatements.BatchSqlState, Table), (refused.SqlState, TableOf(refused)));
    }

    [DatabaseFact]
    public async Task ReadyNeedsASealThatReachesTheApprovalAndTheApprovalStillHolding()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        _ = await SendAsync(world, request);
        var row = Ready(request);

        var withoutSeal = await RefusedAsync(world, Conductor, WithEvent, row);
        _ = await SealAsync(world, CustodyAuthor.System);
        await ExpireAsync(world);
        var expired = await RefusedAsync(world, Conductor, WithEvent, row);

        Assert.Equal((CustodyStatements.ReversalSqlState, "export_run_sealed"), (withoutSeal.SqlState, withoutSeal.ConstraintName));
        Assert.Equal((CustodyStatements.ReversalSqlState, "export_run_approved"), (expired.SqlState, expired.ConstraintName));
    }

    [DatabaseFact]
    public async Task ProductionThatClosedHasTheFormOfTheTable()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await SealedAsync(world);
        var blocked = row with { State = "blocked", Content = "", Stopped = 4, Step = "export_blocked" };
        (Row Row, string Constraint)[] cases =
        [
            (blocked with { State = "zqx" }, "export_run_state_listed"),
            (blocked with { Stopped = 1 }, "export_run_stop_listed"),
            (blocked with { Stopped = 12 }, "export_run_stop_listed"),
            (row with { Content = "zqx" }, "export_run_content_form"),
            (row with { Version = "zqx um texto" }, "export_run_core_version_form"),
            (row with { Sanitization = "zqx" }, "export_run_sanitization_version_form"),
            (blocked with { Stopped = 0 }, "export_run_whole"),
            (blocked with { Content = Digest }, "export_run_whole"),
            (row with { Stopped = 4 }, "export_run_whole"),
            (row with { Content = "" }, "export_run_whole"),
        ];

        foreach (var (written, constraint) in cases)
        {
            var refused = await RefusedAsync(world, Conductor, Close, written);
            Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
        }
    }

    [DatabaseFact]
    public async Task ProductionClosedWithoutItsEventOrWithAnotherIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await SealedAsync(world);
        var blocked = row with { State = "blocked", Content = "", Stopped = 4, Step = "export_blocked" };
        (string Statement, Row Row)[] cases =
        [
            (Close, row),
            (Close, blocked),
            (WithEvent, row with { About = row.About + 1000 }),
            (WithEvent, row with { Told = "producao=", Said = "producao=9" }),
            (WithEvent, row with { Told = "conteudo=1", Said = "conteudo=2" }),
            (WithEvent, row with { Told = "selo=", Said = "selo=9" }),
            (WithEvent, blocked with { Told = "conferencia=4", Said = "conferencia=5" }),
        ];

        foreach (var (statement, written) in cases)
        {
            var refused = await RefusedAsync(world, Conductor, statement, written);
            Assert.Equal((CustodyStatements.WithoutEventSqlState, Table), (refused.SqlState, TableOf(refused)));
        }
    }

    [DatabaseFact]
    public async Task EventRecordedBeforeTheClosingDoesNotCloseTheProduction()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await SealedAsync(world);
        _ = await WriteAsync(world, Conductor, EventAlone, row);

        var refused = await RefusedAsync(world, Conductor, Close, row);
        _ = await WriteAsync(world, Conductor, WithEvent, row);

        Assert.Equal((CustodyStatements.WithoutEventSqlState, Table), (refused.SqlState, TableOf(refused)));
        Assert.Equal("2/1", await world.ScalarAsync("SELECT count(*) || '/' || count(DISTINCT reference) FROM public.custody_event WHERE step = 'export_produced'"));
    }

    [DatabaseFact]
    public async Task ProductionThatClosedNeverChangesAndNoneGoes()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await SealedAsync(world);
        _ = await WriteAsync(world, Conductor, WithEvent, row);

        PostgresException[] refused =
        [
            await RefusedAsync(world, Conductor, WithEvent, row),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "UPDATE content.export_run SET ended_at = NULL, state = 'checking'")),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "DELETE FROM content.export_run")),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "TRUNCATE content.export_run CASCADE")),
        ];

        Assert.All(refused, one => Assert.Equal((CustodyStatements.BatchSqlState, Table), (one.SqlState, TableOf(one))));

        // The sixth is export_run_waits_for_the_decision: a tampering not decided on closes no production.
        Assert.Equal(6L, await world.ScalarAsync("SELECT count(*) FROM pg_trigger WHERE tgrelid = 'content.export_run'::regclass AND tgname LIKE 'export_run%' AND tgenabled = 'A'"));
    }

    [DatabaseFact]
    public async Task OpenProductionChangesOnlyInWhatTheSystemConductsAndMayStartAgain()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await SealedAsync(world);
        const string Start = "UPDATE content.export_run SET state = 'checking'";

        _ = await world.InDomainAsync(Conductor, 1, Start);
        _ = await world.InDomainAsync(Conductor, 1, Start);
        PostgresException[] refused =
        [
            await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(Conductor, 1, "UPDATE content.export_run SET state = 'queued'")),
            await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(ContentActor.Person(Curator), 1, Start)),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "SELECT set_config('app.actor', 'system:zqx', true); UPDATE content.export_run SET asked_by = 1, state = 'checking'")),
        ];

        Assert.All(refused, one => Assert.Equal((CustodyStatements.BatchSqlState, Table), (one.SqlState, TableOf(one))));
        Assert.Equal("checking/3", await world.AsSuperuserInDomainAsync(1, "SELECT state || '/' || asked_by FROM content.export_run"));
    }

    // Sent to be produced under a seal that reaches its approval, with what closes it ready.
    private static async Task<Row> SealedAsync(ContentWorld world)
    {
        var request = await ApprovedAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);
        _ = await SendAsync(world, request);
        return Ready(request);
    }

    private static Row Ready(long request) => new("ready", 0, Digests.Content, request, "export_produced");

    private static Task<PostgresException> RefusedInsertAsync(ContentWorld world, ContentActor actor, long request, long person) =>
        Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(actor, 1, Insert, ("domain", 1), ("request", request), ("person", person)));

    private static Task<PostgresException> RefusedAsync(ContentWorld world, ContentActor actor, string statement, Row row) =>
        Assert.ThrowsAsync<PostgresException>(() => WriteAsync(world, actor, statement, row));

    private static Task<object?> WriteAsync(ContentWorld world, ContentActor actor, string statement, Row row) => world.InDomainAsync(
        actor, 1, statement,
        ("state", row.State), ("stopped", row.Stopped), ("content", row.Content), ("core", row.Version), ("sanitization", row.Sanitization),
        ("about", row.About), ("step", row.Step), ("told", row.Told), ("said", row.Said));

    private static string TableOf(PostgresException refused) => $"{refused.SchemaName}.{refused.TableName}";

    // The event is about the request produced and says what the database answers, unless the case says otherwise.
    private sealed record Row(string State, int Stopped, string Content, long About, string Step, string Told = "zqx", string Said = "zqx")
    {
        public string Version { get; init; } = Versions.Core;

        public string Sanitization { get; init; } = Versions.Sanitization;
    }
}
