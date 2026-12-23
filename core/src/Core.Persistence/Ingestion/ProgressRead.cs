namespace Core.Persistence.Ingestion;

/// <summary>
/// The counts of a domain, or of one of its batches, as last published: how many items hold each condition and, of the domain whole, how many batches hold each state and how far the
/// campaign went. A count absent is zero.
/// </summary>
public sealed record ProgressRead
{
    /// <summary>How the reading ended; the counts are empty unless it is <see cref="ProgressOutcome.Read"/>.</summary>
    public required ProgressOutcome Outcome { get; init; }

    /// <summary>How many items of accepted batches hold each condition: the sum of the counts each batch published.</summary>
    public IReadOnlyDictionary<CollectionCondition, long> Conditions { get; init; } = new Dictionary<CollectionCondition, long>();

    /// <summary>How many items of each accepted batch hold each condition, as the batch last published, by the batch; a batch absent holds none.</summary>
    public IReadOnlyDictionary<long, IReadOnlyDictionary<CollectionCondition, long>> ConditionsByBatch { get; init; } = new Dictionary<long, IReadOnlyDictionary<CollectionCondition, long>>();

    /// <summary>How many batches hold each state; empty when the reading is of one batch.</summary>
    public IReadOnlyDictionary<BatchState, long> Batches { get; init; } = new Dictionary<BatchState, long>();

    /// <summary>When the latest of the counts by condition was published; none when no item was counted.</summary>
    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>When the oldest of them was: the batches publish apart, and the domain adds them up.</summary>
    public DateTimeOffset? PublishedSince { get; init; }

    /// <summary>The campaign open in the domain or, with none open, the last one closed; none when no campaign was opened, or when the reading is of one batch.</summary>
    public ProgressCampaign? Campaign { get; init; }
}
