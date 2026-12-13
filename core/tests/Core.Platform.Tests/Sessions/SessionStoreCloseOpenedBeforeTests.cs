using Core.Platform.Sessions;

namespace Core.Platform.Tests.Sessions;

/// <summary>
/// Ending a session opened before a revocation (#114), told as a time ago so the clock of the database never meets the clock of the store: the one opened before goes, the one opened
/// after stays, and nobody else's is touched.
/// </summary>
public sealed class SessionStoreCloseOpenedBeforeTests
{
    private readonly AdjustableClock clock = new();
    private readonly SessionStore store;

    public SessionStoreCloseOpenedBeforeTests()
    {
        store = new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30)), clock);
    }

    [Fact]
    public void ASessionOpenedBeforeTheCutEndsAndOneOpenedAfterItStays()
    {
        var before = store.Open(7);
        clock.Advance(TimeSpan.FromSeconds(2));
        var after = store.Open(7);
        clock.Advance(TimeSpan.FromSeconds(1));
        var ago = TimeSpan.FromSeconds(2);

        var (endedBefore, endedAfter) = (store.CloseOpenedBefore(before, ago), store.CloseOpenedBefore(after, ago));

        Assert.Equal((true, false, null, 7L), (endedBefore, endedAfter, store.Resolve(before), store.Resolve(after)));
    }

    [Fact]
    public void ASessionOpenedAtTheCutStays()
    {
        var at = store.Open(7);
        clock.Advance(TimeSpan.FromSeconds(2));

        Assert.False(store.CloseOpenedBefore(at, TimeSpan.FromSeconds(2)));
        Assert.Equal(7L, store.Resolve(at));
    }

    [Fact]
    public void AnUnknownOrMissingIdentifierEndsNothing()
    {
        var other = store.Open(8);
        clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal((false, false, 8L), (store.CloseOpenedBefore("zqx-desconhecida", TimeSpan.Zero), store.CloseOpenedBefore(null, TimeSpan.Zero), store.Resolve(other)));
    }
}
