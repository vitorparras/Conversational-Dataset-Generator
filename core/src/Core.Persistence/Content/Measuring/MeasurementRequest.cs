namespace Core.Persistence.Content.Measuring;

/// <summary>What is asked to be measured.</summary>
/// <param name="Campaigns">The campaigns asked for; more than one is refused, since each has its own declaration and they do not add up.</param>
/// <param name="EveryReplicated">Whether every occurrence of the same message counts, instead of one.</param>
/// <param name="Limit">The limit of the small slice of the domain: by how much the base has to have changed since the last measurement.</param>
public sealed record MeasurementRequest(IReadOnlyList<long> Campaigns, bool EveryReplicated, int Limit);
