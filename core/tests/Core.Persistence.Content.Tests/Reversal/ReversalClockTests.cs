using Core.Persistence.Content;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Reversal.ReversalAsks;
using static Core.Persistence.Tests.Reversal.ReversalReveals;

namespace Core.Persistence.Tests.Reversal;

/// <summary>
/// The database is the only clock of the term of an authorization (issue 915): a clock of the application a year away from it changes neither where a request stands nor what an
/// act on it becomes, because the storage judges with the moment the database gives in the same transaction, the one the triggers judge with.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalClockTests
{
    private static readonly TimeSpan Year = TimeSpan.FromDays(365);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TermToComeForTheDatabaseIsAuthorizedWithTheApplicationClockAhead()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, second) = (await ReversalRows.RequestAsync(world, 1, 3), await SecondCuratorAsync(world));
        var requests = new ReversalRequests(world.DataSource, world.Content, new ShiftedClock(Year));

        var authorized = await requests.AuthorizeAsync(new ReversalAct(1, request, second), DateTimeOffset.UtcNow.AddDays(1), Token);

        Assert.Equal(ReversalOutcome.Recorded, authorized.Outcome);
        Assert.Equal(ReversalState.Authorized, (await world.ReversalRequestReader.ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, request, Token))!.State);
    }

    [DatabaseFact]
    public async Task LapsedAuthorizationForTheDatabaseIsRenewedWithTheApplicationClockBehind()
    {
        await using var world = await ContentWorld.CreateAsync();
        var (request, second) = (await ReversalRows.RequestAsync(world, 1, 3), await SecondCuratorAsync(world));
        await ReversalRows.ExpiredAsync(world, (1, request), 1);
        var requests = new ReversalRequests(world.DataSource, world.Content, new ShiftedClock(-Year));

        var renewed = await requests.AuthorizeAsync(new ReversalAct(1, request, second), DateTimeOffset.UtcNow.AddDays(7), Token);

        Assert.Equal((ReversalOutcome.Recorded, 2L), (renewed.Outcome, await CountAsync(world, CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task AuthorizationInForceForTheDatabaseRevealsWithTheApplicationClockAhead()
    {
        await using var world = await ContentWorld.CreateAsync();
        var authorized = await AuthorizedAsync(world);
        var revelations = new ReversalRevelations(world.DataSource, world.Reader, new ShiftedClock(Year));

        var revealed = await revelations.RevealAsync(ByWhoAsked(authorized.Request), Token);

        Assert.Equal((ReversalOutcome.Recorded, PseudonymizedTexts.OriginalOf(authorized.Marker)), (revealed.Outcome, revealed.Identity));
    }

    [DatabaseFact]
    public async Task MomentOfTheTermIsTheOneOfTheTransactionWhileTheMachineClockMovesOn()
    {
        await using var world = await ContentWorld.CreateAsync();
        await using var connection = await world.DataSource.OpenConnectionAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var aged = new NpgsqlCommand("SELECT pg_catalog.now() FROM pg_catalog.pg_sleep(0.2)", connection, transaction);
        var started = (DateTime)(await aged.ExecuteScalarAsync(Token))!;

        var now = await ReversalStanding.NowAsync(new CustodyScope(connection, transaction), Token);

        Assert.Equal(started, now.UtcDateTime);
    }

    /// <summary>The clock of the system moved by the shift given; its pauses are the system's.</summary>
    private sealed class ShiftedClock(TimeSpan shift) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + shift;
    }
}
