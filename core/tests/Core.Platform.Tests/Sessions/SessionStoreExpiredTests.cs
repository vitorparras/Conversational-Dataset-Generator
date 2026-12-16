using Core.Platform.Sessions;

namespace Core.Platform.Tests.Sessions;

/// <summary>What the store says of a session that passed a limit, and of no other: not of one open, closed by any means or unknown, and without using the one asked about.</summary>
public sealed class SessionStoreExpiredTests
{
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Absolute = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);
    private static readonly TimeSpan Kept = TimeSpan.FromDays(7);

    private readonly AdjustableClock clock = new();
    private readonly SessionStore store;

    public SessionStoreExpiredTests()
    {
        store = new SessionStore(new SessionLifetimes(Idle, Absolute), clock);
    }

    [Fact]
    public void SessionThatPassedTheIdleLimitHasExpired()
    {
        var identifier = store.Open(7);

        clock.Advance(Idle + Tick);

        Assert.True(store.HasExpired(identifier));
    }

    [Fact]
    public void SessionInContinuousUseThatPassedTheAbsoluteLimitHasExpired()
    {
        var identifier = store.Open(7);
        clock.Advance(Idle);
        _ = store.Resolve(identifier);
        clock.Advance(Idle);
        _ = store.Resolve(identifier);
        clock.Advance(Idle);
        _ = store.Resolve(identifier);

        clock.Advance(Tick);

        Assert.True(store.HasExpired(identifier));
    }

    [Fact]
    public void SessionRefusedForALimitIsStillKnownAsExpired()
    {
        var identifier = store.Open(7);
        clock.Advance(Idle + Tick);

        var refused = store.Resolve(identifier);

        Assert.Null(refused);
        Assert.True(store.HasExpired(identifier));
    }

    [Fact]
    public void SessionForgottenWhenAnotherOpensIsStillKnownAsExpired()
    {
        var identifier = store.Open(7);
        clock.Advance(Idle + Tick);

        _ = store.Open(8);

        Assert.True(store.HasExpired(identifier));
    }

    [Fact]
    public void ExpiredSessionIsForgottenAfterTheTimeItIsKept()
    {
        var identifier = store.Open(7);
        clock.Advance(Idle + Tick);
        _ = store.Resolve(identifier);
        clock.Advance(Kept);
        _ = store.Open(8);
        var atTheLimit = store.HasExpired(identifier);
        clock.Advance(Tick);

        _ = store.Open(8);

        Assert.True(atTheLimit);
        Assert.False(store.HasExpired(identifier));
    }

    [Fact]
    public void OpenSessionHasNotExpiredAndAskingDoesNotUseIt()
    {
        var identifier = store.Open(7);
        clock.Advance(Idle);

        var atTheLimit = store.HasExpired(identifier);
        clock.Advance(Tick);

        Assert.False(atTheLimit);
        Assert.Null(store.Resolve(identifier));
    }

    [Fact]
    public void SessionClosedByAnyMeansHasNotExpired()
    {
        var left = store.Open(1);
        var ended = store.Open(2);
        var other = store.Open(3);
        var listed = store.Open(4);
        var revoked = store.Open(5);
        clock.Advance(Tick);

        store.Close(left);
        _ = store.CloseOf(2);
        _ = store.CloseOthersOf(3, keptIdentifier: null);
        _ = store.CloseListed(4, Assert.Single(store.ListOf(4, currentIdentifier: null)).ListingId);
        _ = store.CloseOpenedBefore(revoked, TimeSpan.Zero);

        Assert.All([left, ended, other, listed, revoked], identifier => Assert.Null(store.Resolve(identifier)));
        Assert.All([left, ended, other, listed, revoked], identifier => Assert.False(store.HasExpired(identifier)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("zqx-desconhecida")]
    public void IdentifierTheStoreNeverKnewHasNotExpired(string? identifier) => Assert.False(store.HasExpired(identifier));
}
