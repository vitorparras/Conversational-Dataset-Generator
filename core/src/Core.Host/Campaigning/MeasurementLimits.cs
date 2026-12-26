namespace Core.Host.Campaigning;

/// <summary>What the configuration declares about the results of the agreement of each domain, by its name.</summary>
/// <param name="SmallSlice">The limit of the small slice; a domain with none has no result shown.</param>
/// <param name="Reliable">The items from which a result is reliable, in the domains that declare another number than the one of every domain.</param>
internal sealed record MeasurementLimits(IReadOnlyDictionary<string, int> SmallSlice, IReadOnlyDictionary<string, int> Reliable)
{
    /// <summary>How often a session may measure; apart from the opinion, which is asked for right after a measurement.</summary>
    internal RepetitionLimit Measuring { get; } = new();

    /// <summary>How often a session may issue an opinion.</summary>
    internal RepetitionLimit Issuing { get; } = new();

    internal static MeasurementLimits Of(IReadOnlyDictionary<string, string> values) => new(MetricsConfiguration.Limits(values), MetricsConfiguration.ReliableBases(values));

    internal int ReliableOf(string domain) => Reliable.GetValueOrDefault(domain, MetricsConfiguration.ReliableBase);
}
