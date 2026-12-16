namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>The clock of the system, ahead of it by what the test says, so that a session runs out of time without the test waiting for it.</summary>
internal sealed class AheadClock : TimeProvider
{
    private long ahead;

    public void Advance(TimeSpan by) => _ = Interlocked.Add(ref ahead, by.Ticks);

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow().AddTicks(Interlocked.Read(ref ahead));
}
