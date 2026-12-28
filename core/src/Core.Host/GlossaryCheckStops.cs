using System.Collections.Concurrent;

namespace Core.Host;

/// <summary>
/// The domains where the check of the glossary stopped by a failure, written by the worker and read by the screen of the curation. Each is tried again after its own pause,
/// however fast the others go, and stays stopped until a step of it is made. In memory: the next process finds the failure again.
/// </summary>
internal sealed class GlossaryCheckStops
{
    private readonly ConcurrentDictionary<int, long> stopped = new();
    private readonly TimeProvider time;

    /// <summary>No domain stopped yet.</summary>
    /// <param name="time">The clock the pause is measured with.</param>
    public GlossaryCheckStops(TimeProvider time) => this.time = time;

    internal void Stop(int domainId) => stopped[domainId] = time.GetTimestamp();

    internal void Clear(int domainId) => _ = stopped.TryRemove(domainId, out _);

    internal bool IsStopped(int domainId) => stopped.ContainsKey(domainId);

    /// <summary>Whether the pause of the domain since its last failure is not over.</summary>
    /// <param name="domainId">The domain.</param>
    internal bool IsPaused(int domainId) => stopped.TryGetValue(domainId, out var since) && time.GetElapsedTime(since) < GlossaryCheckService.Pause;
}
