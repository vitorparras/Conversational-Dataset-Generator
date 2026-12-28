using Core.Persistence.Custody;

namespace Core.Host.Supervision;

/// <summary>What the restarter works with: how it learns of a loss, one attempt by its number, the writing in the chain, absent with no database, where it tells how each loss ended, and the sign that the core is ending.</summary>
internal sealed record RestartPlan(
    Func<CancellationToken, Task> LostAsync,
    Func<int, CancellationToken, Task<StartOutcome>> RestartAsync,
    Func<CustodyEvent, CancellationToken, Task<CustodyResult>>? AppendAsync,
    Action<LastRestart> Tell,
    CancellationToken Stopping);
