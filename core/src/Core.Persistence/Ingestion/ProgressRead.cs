namespace Core.Persistence.Ingestion;

/// <summary>The counts of a domain: how many batches hold each state and how far the campaign went, as last published. A count absent is zero.</summary>
public sealed record ProgressRead
{
    /// <summary>How the reading ended; the counts are empty unless it is <see cref="ProgressOutcome.Read"/>.</summary>
    public required ProgressOutcome Outcome { get; init; }

    /// <summary>How many batches hold each state.</summary>
    public IReadOnlyDictionary<BatchState, long> Batches { get; init; } = new Dictionary<BatchState, long>();

    /// <summary>The campaign open in the domain or, with none open, the last one closed; none when no campaign was opened.</summary>
    public ProgressCampaign? Campaign { get; init; }
}
