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
        "INSERT INTO content.export_decision (domain_id, request_id, outcome, reason, decided_by) VALUES (1, @request, @outcome, nullif(@reason, ''), @person)";

    private const string WithEvent =
        Insert + "; INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT @author, false, 'export_request', request_id, 'export_' || outcome, 'administrative_act', replace(public.export_decision_reference(d), @told, @said) FROM content.export_decision d";

    private const string Rows = "SELECT count(*) FROM content.export_decision";

    [DatabaseTheory]
    [InlineData("approved", "")]
    [InlineData("refused", "wrong_set")]
    public async Task DatabaseRefusesTheOwnApproval(string outcome, string reason)
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world) with { Person = Curator, Outcome = outcome, Reason = reason };

        var refused = await RefusedAsync(world, ContentActor.Person(Curator), Insert, row);

        Assert.Equal((CustodyStatements.ReversalSqlState, "export_decision_of_another"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task WithoutTheFunctionIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);
        var second = row.Person;

        PostgresException[] refused =
        [
            await RefusedAsync(world, ContentActor.Person(1), Insert, row with { Person = 1 }),
            await RefusedAsync(world, ContentActor.Person(1), Insert, row),
            await RefusedAsync(world, ContentActor.Person(second), Insert, row with { Person = 1 }),
            await RefusedAsync(world, ContentActor.Of(SystemWork.GuaranteeCheck), Insert, row),
        ];

        Assert.All(refused, one => Assert.Equal((CustodyStatements.ReversalSqlState, "export_decision_by_the_curation"), (one.SqlState, one.ConstraintName)));
    }

    [DatabaseTheory]
    [InlineData(null)]
    [InlineData(ExportCheckOutcome.Changed)]
    [InlineData(ExportCheckOutcome.Unread)]
    public async Task DatabaseRefusesTheApprovalTheCheckDoesNotAllowAndTakesTheRefusal(ExportCheckOutcome? check)
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world, check);

        var refused = await RefusedAsync(world, ContentActor.Person(row.Person), WithEvent, row);
        _ = await WriteAsync(world, ContentActor.Person(row.Person), WithEvent, row with { Outcome = "refused", Reason = "wrong_set" });

        Assert.Equal((CustodyStatements.ReversalSqlState, "export_approval_after_the_check"), (refused.SqlState, refused.ConstraintName));
        Assert.Equal("refused", await world.AsSuperuserInDomainAsync(1, "SELECT outcome FROM content.export_decision"));
    }

    [DatabaseFact]
    public async Task DatabaseTakesTheApprovalOfWhatTheProductionWouldStopAt()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world, ExportCheckOutcome.Blocked);

        _ = await WriteAsync(world, ContentActor.Person(row.Person), WithEvent, row);

        Assert.Equal("approved", await world.AsSuperuserInDomainAsync(1, "SELECT outcome FROM content.export_decision"));
    }

    [DatabaseTheory]
    [InlineData("zqx", "", "export_decision_listed")]
    [InlineData("refused", "zqx um texto", "export_decision_reason_listed")]
    [InlineData("refused", "", "export_decision_whole")]
    [InlineData("approved", "other", "export_decision_whole")]
    public async Task DecisionIsOneOfTheListAndOnlyARefusalHasAReason(string outcome, string reason, string constraint)
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world) with { Outcome = outcome, Reason = reason };

        var refused = await RefusedAsync(world, ContentActor.Person(row.Person), Insert, row);

        Assert.Equal((PostgresErrorCodes.CheckViolation, constraint), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseFact]
    public async Task ApprovalHoldsForSevenDaysByTheClockOfTheDatabase()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);

        _ = await WriteAsync(world, ContentActor.Person(row.Person), WithEvent, row);

        Assert.True(
            (bool)(await world.AsSuperuserInDomainAsync(1, "SELECT valid_until - decided_at = interval '7 days' AND decided_at BETWEEN now() - interval '1 minute' AND clock_timestamp() FROM content.export_decision"))!);
    }

    [DatabaseTheory]
    [InlineData("INSERT INTO content.export_decision (domain_id, request_id, outcome, decided_by, decided_at) VALUES (1, @request, @outcome, @person, now())")]
    [InlineData("INSERT INTO content.export_decision (domain_id, request_id, outcome, decided_by, valid_until) VALUES (1, @request, @outcome, @person, now())")]
    public async Task ApplicationNeverSaysWhenNorUntilWhen(string statement)
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);

        var refused = await RefusedAsync(world, ContentActor.Person(row.Person), statement, row);

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [DatabaseFact]
    public async Task DecisionWithoutItsEventIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);

        Assert.Equal(CustodyStatements.WithoutEventSqlState, (await RefusedAsync(world, ContentActor.Person(row.Person), Insert, row)).SqlState);
    }

    // The event is of who decided, and says who asked, the set and until when, exactly as the database keeps them.
    [DatabaseTheory]
    [InlineData(true, "zqx", "zqx")]
    [InlineData(false, "pediu=3", "pediu=1")]
    [InlineData(false, "itens=12", "itens=13")]
    [InlineData(false, "ate=2", "ate=3")]
    public async Task DecisionWithAnotherEventIsRefused(bool byAnother, string told, string said)
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);
        row = row with { Author = byAnother ? Curator : row.Person, Told = told, Said = said };

        Assert.Equal(CustodyStatements.WithoutEventSqlState, (await RefusedAsync(world, ContentActor.Person(row.Person), WithEvent, row)).SqlState);
    }

    [DatabaseTheory]
    [InlineData("approved", "")]
    [InlineData("refused", "other")]
    public async Task RequestIsDecidedOnce(string outcome, string reason)
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world) with { Outcome = outcome, Reason = reason };
        _ = await WriteAsync(world, ContentActor.Person(row.Person), WithEvent, row);

        var refused = await RefusedAsync(world, ContentActor.Person(row.Person), Insert, row with { Outcome = "approved", Reason = "" });

        Assert.Equal((PostgresErrorCodes.UniqueViolation, "export_decision_once"), (refused.SqlState, refused.ConstraintName));
    }

    [DatabaseTheory]
    [InlineData("UPDATE content.export_decision SET valid_until = valid_until + interval '1 day'")]
    [InlineData("UPDATE content.export_decision SET outcome = 'refused', reason = 'other', valid_until = NULL")]
    [InlineData("DELETE FROM content.export_decision")]
    [InlineData("TRUNCATE content.export_decision")]
    public async Task DecisionNeverChanges(string statement)
    {
        await using var world = await ContentWorld.CreateAsync();
        var row = await RowAsync(world);
        _ = await WriteAsync(world, ContentActor.Person(row.Person), WithEvent, row);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal((CustodyStatements.BatchSqlState, 1L), (refused.SqlState, await world.AsSuperuserInDomainAsync(1, Rows)));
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

    private static Task<object?> WriteAsync(ContentWorld world, ContentActor actor, string statement, Row row) =>
        world.InDomainAsync(
            actor, 1, statement, ("request", row.Request), ("outcome", row.Outcome), ("reason", row.Reason), ("person", row.Person), ("author", row.Author), ("told", row.Told), ("said", row.Said));

    private sealed record Row(long Request, string Outcome, string Reason, long Person, long Author, string Told, string Said);
}
