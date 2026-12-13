using Core.Persistence.People;

namespace Core.Host.Operators;

/// <summary>What a reset gave: the answer of the registry, the sessions it ended, how the link goes and the link itself only when it goes by hand.</summary>
internal sealed record LinkReset(PersonResult Result, int SessionsEnded, ResetChannel Channel, string? Link);
