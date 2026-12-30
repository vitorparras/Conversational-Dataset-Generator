using Core.Persistence.Custody;

namespace Core.Persistence.Content.Exporting;

/// <summary>What the chain keeps of an act on a request to export.</summary>
/// <param name="Step">The act.</param>
/// <param name="Person">The name of who did it; none when it was the system.</param>
/// <param name="At">When.</param>
public sealed record ExportEvent(CustodyStep Step, string? Person, DateTimeOffset At);
