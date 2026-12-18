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

    public CampaignAgreement Measured() => ObservedAgreementMeasure.Of(Readings, Counting);
}

internal sealed record KnownExpectation(KnownBase Base, KnownCredit Total, KnownCredit Partial, KnownPrincipal Principal);

internal sealed record KnownBase(int Items, int SingleReading, int Undecided, int Replicated, int WholeMaterial);

internal sealed record KnownCredit(string Credit, string? Value);

internal sealed record KnownPrincipal(string Credit, int Items, string? Value, int Tied, int ChosenAgainstTied);
