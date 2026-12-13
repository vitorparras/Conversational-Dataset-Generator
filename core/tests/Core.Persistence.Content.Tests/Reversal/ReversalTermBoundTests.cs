using Core.Persistence.Content;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using static Core.Persistence.Tests.Reversal.ReversalAsks;

namespace Core.Persistence.Tests.Reversal;

/// <summary>
/// The bounds of the term (issue 915): a request asks for at most 365 days, and an authorization holds at most until the last day of the term asked, counted from the day it is given
/// in universal time; the database refuses either by its own name, apart from the judgment of the application.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReversalTermBoundTests
{
    /// <summary>The first instant past the last day of a term of thirty days asked, counted from the day of the database in universal time.</summary>
    private const string PastTheTerm = "((now() AT TIME ZONE 'UTC')::date + 31)::timestamp AT TIME ZONE 'UTC'";

    private const string Moment = "now() + @term::interval";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RequestOfMoreThan365DaysIsRefusedByTheDatabase()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReversalRows.RequestForAsync(world, (1, 3), 366));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "reversal_request_term", 0L), (refused.SqlState, refused.ConstraintName, await CountAsync(world, CountRequests)));
    }

    [DatabaseFact]
    public async Task RequestOf365DaysIsWrittenByTheDatabase()
    {
        await using var world = await ContentWorld.CreateAsync();

        var request = await ReversalRows.RequestForAsync(world, (1, 3), 365);

        Assert.Equal(365, await world.OwnerInDomainAsync(1, "SELECT term_days FROM content.reversal_request WHERE id = @id", ("id", request)));
    }

    [DatabaseFact]
    public async Task AuthorizationLongerThanTheTermAskedIsRefusedByTheDatabase()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ReversalRows.RequestAsync(world, 1, 3);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => AuthorizeUntilAsync(world, request, PastTheTerm));

        Assert.Equal(
            (CustodyStatements.ReversalSqlState, "reversal_authorization_longer_than_asked", 0L),
            (refused.SqlState, refused.ConstraintName, await CountAsync(world, CountAuthorizations)));
    }

    [DatabaseFact]
    public async Task AuthorizationUntilTheLastDayOfTheTermAskedIsWrittenByTheDatabase()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ReversalRows.RequestAsync(world, 1, 3);

        _ = await AuthorizeUntilAsync(world, request, PastTheTerm + " - interval '1 microsecond'");

        Assert.Equal(1L, await CountAsync(world, CountAuthorizations));
    }

    [DatabaseFact]
    public async Task AuthorizationLongerThanTheTermAskedWritesNoRowAndNoEvent()
    {
        await using var world = await ContentWorld.CreateAsync();
        var second = await SecondCuratorAsync(world);
        var request = await AskedAsync(world);
        var events = await CountAsync(world, CountEvents);
        var lastDay = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime).AddDays(30);

        var longer = await world.ReversalRequests.AuthorizeAsync(new ReversalAct(1, request, second), new DateTimeOffset(lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), Token);

        Assert.Equal((ReversalOutcome.LongerThanAsked, 0L, events), (longer.Outcome, await CountAsync(world, CountAuthorizations), await CountAsync(world, CountEvents)));
        Assert.Equal(ReversalState.Pending, (await world.ReversalRequestReader.ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, request, Token))!.State);
    }

    [DatabaseFact]
    public async Task ShortenedAuthorizationHoldsUntilTheMomentChosen()
    {
        await using var world = await ContentWorld.CreateAsync();
        var second = await SecondCuratorAsync(world);
        var request = await AskedAsync(world);
        var until = new DateTimeOffset(DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime).AddDays(2).ToDateTime(new TimeOnly(23, 59, 59)), TimeSpan.Zero);

        var shortened = await world.ReversalRequests.AuthorizeAsync(new ReversalAct(1, request, second), until, Token);

        var read = await world.ReversalRequestReader.ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, request, Token);
        Assert.Equal((ReversalOutcome.Recorded, ReversalState.Authorized, (DateTimeOffset?)until), (shortened.Outcome, read!.State, read.ValidUntil));
    }

    private static Task<object?> AuthorizeUntilAsync(ContentWorld world, long request, string until) =>
        world.InDomainAsync(1, ReversalRows.Authorization.Replace(Moment, until, StringComparison.Ordinal), ("domain", 1), ("request", request), ("person", 1L));
}
