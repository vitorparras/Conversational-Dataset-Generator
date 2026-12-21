namespace Core.Agreement.Tests;

/// <summary>One case of the synthetic set: the readings, how the replicated ones count, and the answers.</summary>
internal sealed record KnownCase(string Name, string ReplicatedCounting, IReadOnlyList<ItemReading> Readings, KnownExpectation Expected)
{
    public ReplicatedCounting Counting => ReplicatedCounting switch
    {
        "once" => Agreement.ReplicatedCounting.Once,
        "every" => Agreement.ReplicatedCounting.Every,
        _ => throw new InvalidOperationException($"{Name} counts the replicated items in an unknown way."),
    };

    /// <summary>The dimensions the readings of the case use, each admitting the values they give it.</summary>
    private IReadOnlyCollection<MeasuredAxis> Axes =>
        [.. Readings.SelectMany(reading => reading.Dimensions).GroupBy(given => given.Key, given => given.Value).Select(axis => new MeasuredAxis(axis.Key, [.. axis.Distinct()]))];

    public CampaignMeasurement MeasuredWhole() => CampaignMeasure.Of(Readings, new CampaignConventions(Counting, Axes, SuggestionOffered: true));

    public CampaignAgreement Measured() => ObservedAgreementMeasure.Of(Readings, Counting);

    public DimensionsAgreement MeasuredDimensions() => DimensionMeasure.Of(Readings, Counting, Axes);

    /// <summary>The boundary of the case that declares a tolerance; none in the others, which mark no span.</summary>
    public BoundaryAgreement? MeasuredBoundary() => Expected.Boundary is { } boundary ? BoundaryMeasure.Of(Readings, Counting, boundary.Tolerance) : null;

    public IReadOnlyList<KnownValue> MeasuredValues()
    {
        var (observed, alpha) = (Measured(), AlphaMeasure.Of(Readings, Counting));
        return
        [
            Observed("total", observed.Total),
            Observed("partial", observed.Partial),
            Observed("principal", observed.Principal.Observed),
            .. KappaMeasure.OfEachPair(Readings, Counting).Select(kappa =>
                new KnownValue($"kappa {kappa.First.Person} {kappa.Second.Person}", kappa.Observed.Items, kappa.Observed.Value, kappa.Chance, kappa.Value)),
            new KnownValue("uniform alpha", alpha.Base.Items, alpha.Uniform.ObservedDisagreement, alpha.Uniform.ChanceDisagreement, alpha.Uniform.Value),
            new KnownValue("overlap alpha", alpha.Base.Items, alpha.Overlap.ObservedDisagreement, alpha.Overlap.ChanceDisagreement, alpha.Overlap.Value),
            .. MeasuredDimensions().Axes.Select(result => Observed($"dimension {result.Axis.Axis}", result.Observed)),
            .. MeasuredBoundary() is { } boundary ? [Observed("boundary", boundary.Observed)] : Array.Empty<KnownValue>(),
        ];
    }

    private static KnownValue Observed(string measure, ObservedAgreement observed) => new(measure, observed.Items, observed.Credit, null, observed.Value);
}
