using Core.Persistence.Content;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>The table refuses by itself what the application would not write: the decision of who asked, of who does not curate, a second one, one without its own event, and any change of it.</summary>
[Trait("Category", "Database")]
public sealed class ExportDecisionTableTests
{
    private const string Insert =
        "INSERT INTO content.export_decision (domain_id, request_id, outcome, reason, decided_by) VALUES (@domain, @request, @outcome, nullif(@reason, ''), @person)";

    private const string WithEvent =
        Insert + "; INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT @author, false, 'export_request', @about, 'export_' || outcome, 'administrative_act', replace(public.export_decision_reference(d), @told, @said) FROM content.export_decision d";

    private const string Table = "content.export_decision";

    private const string Rows = "SELECT count(*) FROM content.export_decision";

    [DatabaseFact]
    public async Task DatabaseRefusesTheOwnApproval()
    {
        await using var world = await ContentWorld.CreateAsync();
        var own = await RowAsync(world) with { Person = Curator };

        PostgresException[] refused =
        [
            await RefusedAsync(world, ContentActor.Person(Curator), Insert, own),
            await RefusedAsync(world, ContentActor.Person(Curator), Insert, own with { Outcome = "refused", Reason = "wrong_set" }),
        ];

        Assert.All(refused, one => Assert.Equal((CustodyStatements.ReversalSqlState, "export_decision_of_another", Table), (one.SqlState, one.ConstraintName, TableOf(one))));
    }

    [DatabaseFact]
    public async Task WithoutTheFunctionIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);

        PostgresException[] refused =
        [
            await RefusedAsync(world, ContentActor.Person(1), Insert, row with { Person = 1 }),
            await RefusedAsync(world, ContentActor.Person(1), Insert, row),
            await RefusedAsync(world, ContentActor.Person(row.Person), Insert, row with { Person = 1 }),
            await RefusedAsync(world, ContentActor.Of(SystemWork.GuaranteeCheck), Insert, row),
        ];

        Assert.All(refused, one => Assert.Equal((CustodyStatements.ReversalSqlState, "export_decision_by_the_curation", Table), (one.SqlState, one.ConstraintName, TableOf(one))));
    }

    [DatabaseFact]
    public async Task DatabaseRefusesTheApprovalTheCheckDoesNotAllowAndTakesTheRefusal()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world, null);
        var campaign = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!;
        var (changed, unread, blocked) = (await AskOfAsync(world, campaign), await AskOfAsync(world, campaign), await AskOfAsync(world, campaign));
        await CheckAsync(world, changed, ExportCheckOutcome.Changed);
        await CheckAsync(world, unread, ExportCheckOutcome.Unread);
        await CheckAsync(world, blocked, ExportCheckOutcome.Blocked);
        var act = ContentActor.Person(row.Person);

        foreach (var request in new[] { row.Request, changed, unread })
        {
            var refused = await RefusedAsync(world, act, WithEvent, row with { Request = request });
            Assert.Equal((CustodyStatements.ReversalSqlState, "export_approval_after_the_check", Table), (refused.SqlState, refused.ConstraintName, TableOf(refused)));
            _ = await WriteAsync(world, act, WithEvent, row with { Request = request, Outcome = "refused", Reason = "wrong_set" });
        }

        _ = await WriteAsync(world, act, WithEvent, row with { Request = blocked });
        Assert.Equal("refused,refused,refused,approved", await world.AsSuperuserInDomainAsync(1, "SELECT string_agg(outcome, ',' ORDER BY request_id) FROM content.export_decision"));
    }

    [DatabaseFact]
    public async Task DecisionIsOneOfTheListAndOnlyARefusalHasAReason()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);
        (string Outcome, string Reason, string Constraint)[] cases =
        [
            ("zqx", "", "export_decision_listed"),
            ("refused", "zqx um texto", "export_decision_reason_listed"),
            ("refused", "", "export_decision_whole"),
            ("approved", "other", "export_decision_whole"),
        ];

        foreach (var (outcome, reason, constraint) in cases)
        {
            var refused = await RefusedAsync(world, ContentActor.Person(row.Person), Insert, row with { Outcome = outcome, Reason = reason });
            Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
        }
    }

    [DatabaseFact]
    public async Task ApprovalHoldsForSevenDaysByTheClockOfTheDatabaseAndNeverByTheApplication()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);

        _ = await WriteAsync(world, ContentActor.Person(row.Person), WithEvent, row);

        Assert.True(
            (bool)(await world.AsSuperuserInDomainAsync(1, "SELECT valid_until - decided_at = interval '7 days' AND decided_at BETWEEN now() - interval '1 minute' AND clock_timestamp() FROM content.export_decision"))!);
        Assert.Equal(
            "decided_by=true,decided_at=false,valid_until=false",
            await world.ScalarAsync(
                "SELECT string_agg(name || '=' || has_column_privilege('app', 'content.export_decision', name, 'INSERT'), ',') FROM unnest(ARRAY['decided_by', 'decided_at', 'valid_until']) name"));
    }

    // The event is of who decided, and says who asked, the set and until when, exactly as the database keeps them.
    [DatabaseFact]
    public async Task DecisionWithoutItsEventOrWithAnotherIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);
        var other = await AskOfAsync(world, (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.campaign"))!);
        (string Statement, Row Row)[] cases =
        [
            (Insert, row),
            (WithEvent, row with { Author = Curator }),
            (WithEvent, row with { About = other }),
            (WithEvent, row with { Told = "pediu=3", Said = "pediu=1" }),
            (WithEvent, row with { Told = "itens=12", Said = "itens=13" }),
            (WithEvent, row with { Told = "ate=2", Said = "ate=3" }),
        ];

        foreach (var (statement, written) in cases)
        {
            var refused = await RefusedAsync(world, ContentActor.Person(row.Person), statement, written);
            Assert.Equal((CustodyStatements.WithoutEventSqlState, Table), (refused.SqlState, TableOf(refused)));
        }
    }

    // The event says all that it should, and is written while the decision is, but by another transaction.
    [DatabaseFact]
    public async Task DecisionWithTheEventOfAnotherTransactionIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world) with { Outcome = "refused", Reason = "other" };
        var token = TestContext.Current.CancellationToken;
        await using var transaction = await ContentTransaction.BeginAsync(world.DataSource, ContentActor.Person(row.Person), 1, token);
        _ = await world.InDomainAsync(
            ContentActor.Person(row.Person), 1,
            "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
            + "SELECT @person, false, item_kind, item_id, 'export_refused', reason, reference || ';pediu=3;motivo=other' FROM public.custody_event WHERE step = 'export_requested'",
            ("person", row.Person));
        await using var decision = transaction.CreateCommand(Insert);
        decision.Parameters.AddRange(Values(row).Select(one => new NpgsqlParameter(one.Name, one.Value)).ToArray());
        _ = await decision.ExecuteNonQueryAsync(token);

        Assert.Equal(CustodyStatements.WithoutEventSqlState, (await Assert.ThrowsAsync<PostgresException>(() => transaction.CommitAsync(token))).SqlState);
    }

    // Whoever curates two domains does not take the only decision of a request from the other one, which the row policy hides.
    [DatabaseFact]
    public async Task DecisionIsOfTheDomainOfItsRequest()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);

        var elsewhere = await RefusedAsync(world, ContentActor.Person(row.Person), Insert, row with { Declared = 2, Domain = 2 });
        var undeclared = await RefusedAsync(world, ContentActor.Person(1), Insert, row with { Declared = 2, Person = 1 });

        Assert.Equal((PostgresErrorCodes.ForeignKeyViolation, "export_decision_of_request"), (elsewhere.SqlState, elsewhere.ConstraintName));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, undeclared.SqlState);
    }

    [DatabaseFact]
    public async Task RequestIsDecidedOnce()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);
        _ = await WriteAsync(world, ContentActor.Person(row.Person), WithEvent, row with { Outcome = "refused", Reason = "other" });

        var refused = await RefusedAsync(world, ContentActor.Person(row.Person), Insert, row);

        Assert.Equal((PostgresErrorCodes.UniqueViolation, "export_decision_once"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task DecisionNeverChanges()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);
        _ = await WriteAsync(world, ContentActor.Person(row.Person), WithEvent, row);

        PostgresException[] refused =
        [
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "UPDATE content.export_decision SET valid_until = valid_until + interval '1 day'")),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "UPDATE content.export_decision SET outcome = 'refused', reason = 'other', valid_until = NULL")),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "DELETE FROM content.export_decision")),
            await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, "TRUNCATE content.export_decision")),
        ];

        Assert.All(refused, one => Assert.Equal((CustodyStatements.BatchSqlState, Table), (one.SqlState, TableOf(one))));
        Assert.Equal(1L, await world.AsSuperuserInDomainAsync(1, Rows));
        Assert.Equal(4L, await world.ScalarAsync("SELECT count(*) FROM pg_trigger WHERE tgrelid = 'content.export_decision'::regclass AND tgname LIKE 'export_decision%' AND tgenabled = 'A'"));
    }

    [DatabaseFact]
    public async Task OnlyWhoCuratesReadsADecision()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);
        _ = await WriteAsync(world, ContentActor.Person(row.Person), WithEvent, row);

        Assert.Equal(
            (1L, 0L, 0L),
            (await world.InDomainAsync(ContentActor.Person(Curator), 1, Rows), await world.InDomainAsync(ContentActor.Person(1), 1, Rows), await world.InDomainAsync(ContentActor.Person(Curator), 2, Rows)));
    }

    // An approval by a second person who curates, that the database takes as it is unless the check does not allow it.
    private static async Task<Row> RowAsync(ContentWorld world, ExportCheckOutcome? check = ExportCheckOutcome.Clear)
    {
        var request = await AskAsync(world);
        if (check is { } ended)
        {
            await CheckAsync(world, request, ended);
        }

        var second = await ReversalAsks.SecondCuratorAsync(world);
        return new Row(request, "approved", "", second, second, "zqx", "zqx");
    }

    private static Task<PostgresException> RefusedAsync(ContentWorld world, ContentActor actor, string statement, Row row) =>
        Assert.ThrowsAsync<PostgresException>(() => WriteAsync(world, actor, statement, row));

    private static Task<object?> WriteAsync(ContentWorld world, ContentActor actor, string statement, Row row) => world.InDomainAsync(actor, row.Declared, statement, Values(row));

    private static (string Name, object Value)[] Values(Row row) =>
    [
        ("domain", row.Domain), ("request", row.Request), ("outcome", row.Outcome), ("reason", row.Reason), ("person", row.Person),
        ("author", row.Author), ("about", row.About ?? row.Request), ("told", row.Told), ("said", row.Said),
    ];

    private static string TableOf(PostgresException refused) => $"{refused.SchemaName}.{refused.TableName}";

    // The event is about the request decided, and the domain declared is the one of the row, unless the case says otherwise.
    private sealed record Row(
        long Request, string Outcome, string Reason, long Person, long Author, string Told, string Said, long? About = null, int Declared = 1, int Domain = 1);
}
