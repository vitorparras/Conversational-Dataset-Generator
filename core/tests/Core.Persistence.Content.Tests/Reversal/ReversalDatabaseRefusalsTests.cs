using Core.Persistence.Content;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;
using static Core.Persistence.Tests.Reversal.ReversalAsks;

namespace Core.Persistence.Tests.Reversal;

/// <summary>
/// What an act on a request becomes when the database, and not the application, refuses it (issue 915): each refusal of the reversal is told apart by the name it carries, and one
/// the storage does not know is no request closed.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalDatabaseRefusalsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TermNotToComeRefusedByTheDatabaseIsTermInThePast()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ReversalRows.RequestAsync(world, 1, 3);

        var refused = await AuthorizeStraightAsync(world, request, 1, DateTimeOffset.UtcNow.AddDays(-1));

        Assert.Equal((ReversalOutcome.TermInThePast, 0L), (refused.Outcome, await CountAsync(world, CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task TermLongerThanAskedRefusedByTheDatabaseIsLongerThanAsked()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ReversalRows.RequestAsync(world, 1, 3);

        var refused = await AuthorizeStraightAsync(world, request, 1, DateTimeOffset.UtcNow.AddDays(31));

        Assert.Equal((ReversalOutcome.LongerThanAsked, 0L), (refused.Outcome, await CountAsync(world, CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task OwnAuthorizationRefusedByTheDatabaseIsOwnRequest()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ReversalRows.RequestAsync(world, 1, 3);

        var refused = await AuthorizeStraightAsync(world, request, 3, DateTimeOffset.UtcNow.AddDays(7));

        Assert.Equal((ReversalOutcome.OwnRequest, 0L), (refused.Outcome, await CountAsync(world, CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task SecondAuthorizationRefusedByTheDatabaseIsClosed()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ReversalRows.RequestAsync(world, 1, 3);
        _ = await ReversalRows.AuthorizeAsync(world, (1, request), 1, "7 days");

        var refused = await AuthorizeStraightAsync(world, request, 1, DateTimeOffset.UtcNow.AddDays(7));

        Assert.Equal((ReversalOutcome.Closed, 1L), (refused.Outcome, await CountAsync(world, CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task RevelationByALapsedAuthorizationRefusedByTheDatabaseIsExpired()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ReversalRows.RequestAsync(world, 1, 3);
        await ReversalRows.ExpiredAsync(world, (1, request), 1);
        var authorization = (long)(await world.OwnerInDomainAsync(1, "SELECT id FROM content.reversal_authorization"))!;

        var refused = await RunStraightAsync(world, (ContentQueries.InsertReversalRevelation, [new("domain", NpgsqlDbType.Integer, 1), new("authorization", NpgsqlDbType.Bigint, authorization)]));

        Assert.Equal((ReversalOutcome.Expired, 0L), (refused.Outcome, await CountAsync(world, "SELECT count(*) FROM content.reversal_revelation")));
    }

    [DatabaseFact]
    public async Task SecondAuthorizationMetWhileItWasWrittenIsClosed()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await RunStraightAsync(world, ("DO $$ BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = '23P01', CONSTRAINT = 'reversal_authorization_one_in_force'; END $$", []));

        Assert.Equal(ReversalOutcome.Closed, refused.Outcome);
    }

    [DatabaseFact]
    public async Task ReversalRefusalWithoutAKnownNameIsNotTakenForAClosedRequest()
    {
        await using var world = await ContentWorld.CreateAsync();

        var thrown = await Assert.ThrowsAsync<PostgresException>(() => RunStraightAsync(world, ("DO $$ BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = 'CE007'; END $$", [])));

        Assert.Equal((CustodyStatements.ReversalSqlState, null), (thrown.SqlState, thrown.ConstraintName));
    }

    private static Task<ReversalResult> AuthorizeStraightAsync(ContentWorld world, long request, long personId, DateTimeOffset until) =>
        RunStraightAsync(world, (ContentQueries.InsertReversalAuthorization,
        [
            new("domain", NpgsqlDbType.Integer, 1), new("request", NpgsqlDbType.Bigint, request), new("person", NpgsqlDbType.Bigint, personId),
            new("until", NpgsqlDbType.TimestampTz, until.ToUniversalTime()),
        ]));

    /// <summary>Runs the statement in the domain 1 as an act of the storage that skips every judgment of the application, so that only the database can refuse it.</summary>
    private static Task<ReversalResult> RunStraightAsync(ContentWorld world, (string Statement, Bound[] Values) statement) =>
        ReversalAttempts.RetriedAsync(world.DataSource, async scope =>
        {
            await ContentTransaction.DeclareInScopeAsync(scope, ContentActor.Of(SystemWork.GuaranteeCheck), 1, Token);
            _ = await ScalarAsync(scope, statement, Token);
            return (new ReversalResult(ReversalOutcome.Recorded), null);
        }, TimeProvider.System, Token);
}
