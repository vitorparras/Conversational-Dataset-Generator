namespace Core.Host.Supervision;

/// <summary>How the last loss of the language service ended.</summary>
/// <param name="LostAt">When it was lost.</param>
/// <param name="BackAt">When it came back; null when no attempt was left.</param>
/// <param name="Attempt">The attempt it ended at.</param>
internal sealed record LastRestart(DateTimeOffset LostAt, DateTimeOffset? BackAt, int Attempt);
