using Core.Platform.Sessions;

namespace Core.Platform.Tests.Sessions;

/// <summary>Ending a session opened before a revocation (#114): the one opened before the instant goes, the one opened after it stays, and nobody else's is touched.</summary>
public sealed class SessionStoreCloseOpenedBeforeTests
{
    private readonly AdjustableClock clock = new();
    private readonly SessionStore store;

    public SessionStoreCloseOpenedBeforeTests()
    {
        store = new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30)), clock);
    }

    [Fact]
    public void ASessionOpenedBeforeTheInstantEndsAndOneOpenedAfterItStays()
    {
        var before = store.Open(7);
        clock.Advance(TimeSpan.FromSeconds(1));
        var instant = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromSeconds(1));
        var after = store.Open(7);

        var (endedBefore, endedAfter) = (store.CloseOpenedBefore(before, instant), store.CloseOpenedBefore(after, instant));

        Assert.Equal((true, false, null, 7L), (endedBefore, endedAfter, store.Resolve(before), store.Resolve(after)));
    }

    [Fact]
    public void ASessionOpenedAtTheInstantStays()
    {
        var at = store.Open(7);

        Assert.False(store.CloseOpenedBefore(at, clock.GetUtcNow()));
        Assert.Equal(7L, store.Resolve(at));
    }

    [Fact]
    public void AnUnknownOrMissingIdentifierEndsNothing()
    {
        var other = store.Open(8);
        clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal((false, false, 8L), (store.CloseOpenedBefore("zqx-desconhecida", clock.GetUtcNow()), store.CloseOpenedBefore(null, clock.GetUtcNow()), store.Resolve(other)));
    }
}
