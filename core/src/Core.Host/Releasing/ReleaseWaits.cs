namespace Core.Host.Releasing;

/// <summary>How long each domain whose check did not end waits for the next one: twice the wait before at each failure in a row, up to a ceiling, and nothing once a check ends.</summary>
internal sealed class ReleaseWaits
{
    internal static readonly TimeSpan First = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan Ceiling = TimeSpan.FromHours(1);

    private readonly TimeProvider time;
    private readonly Dictionary<int, (long Since, TimeSpan Lasting)> waits = [];

    internal ReleaseWaits(TimeProvider time) => this.time = time;

    internal bool Holds(int domainId) => waits.TryGetValue(domainId, out var wait) && time.GetElapsedTime(wait.Since) < wait.Lasting;

    internal void Lengthen(int domainId)
    {
        var next = waits.TryGetValue(domainId, out var last) ? last.Lasting * 2 : First;
        waits[domainId] = (time.GetTimestamp(), next < Ceiling ? next : Ceiling);
    }

    internal void End(int domainId) => _ = waits.Remove(domainId);
}
