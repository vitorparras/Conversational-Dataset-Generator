namespace Core.Persistence.Ingestion;

/// <summary>The counts of a domain, or of one of its batches: how many items hold each condition and, of the domain whole, how many batches hold each state. A count absent is zero.</summary>
public sealed record ProgressRead
{
    /// <summary>How the reading ended; the counts are empty unless it is <see cref="ProgressOutcome.Read"/>.</summary>
    public required ProgressOutcome Outcome { get; init; }

    /// <summary>How many items of accepted batches hold each condition.</summary>
    public IReadOnlyDictionary<CollectionCondition, long> Conditions { get; init; } = new Dictionary<CollectionCondition, long>();

    /// <summary>How many items of each accepted batch hold each condition, by the batch; a batch absent holds none.</summary>
    public IReadOnlyDictionary<long, IReadOnlyDictionary<CollectionCondition, long>> ConditionsByBatch { get; init; } = new Dictionary<long, IReadOnlyDictionary<CollectionCondition, long>>();

    /// <summary>How many batches hold each state; empty when the reading is of one batch.</summary>
    public IReadOnlyDictionary<BatchState, long> Batches { get; init; } = new Dictionary<BatchState, long>();
}
