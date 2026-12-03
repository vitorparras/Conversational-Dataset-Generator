namespace Core.Host.Tests;

/// <summary>
/// A clock that stands still at the moment the test sets, in a zone three hours behind universal time, while its timers run in real time: what pauses on it goes on by itself.
/// </summary>
internal sealed class StillClock : TimeProvider
{
    internal DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

    public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("zqx-menos-tres", TimeSpan.FromHours(-3), null, null);

    public override DateTimeOffset GetUtcNow() => Now;
}
