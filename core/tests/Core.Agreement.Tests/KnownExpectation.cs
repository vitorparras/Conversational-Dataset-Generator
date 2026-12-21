namespace Core.Agreement.Tests;

/// <summary>The answers of a case, as the file writes them.</summary>
internal sealed record KnownExpectation(
    KnownBase Base,
    KnownCredit Total,
    KnownCredit Partial,
    KnownPrincipal Principal,
    IReadOnlyList<KnownKappa> Kappa,
    KnownAlpha? AlphaUniform,
    KnownAlpha? AlphaOverlap,
    IReadOnlyList<KnownDimension>? Dimensions,
    KnownBoundary? Boundary,
    KnownRemainder? WithoutAccepted)
{
    /// <summary>What is left without the suggestions accepted unchanged; in a case that has none of them, everything is.</summary>
    public KnownRemainder Remainder() => WithoutAccepted ?? new KnownRemainder(Base.Items, Total.Value, Partial.Value, Principal.Value);

    public IReadOnlyList<KnownValue> Values() =>
    [
        Credited("total", Base.Items, Total.Credit, Total.Value),
        Credited("partial", Base.Items, Partial.Credit, Partial.Value),
        Credited("principal", Principal.Items, Principal.Credit, Principal.Value),
        .. Kappa.Select(kappa => new KnownValue($"kappa {string.Join(' ', kappa.People)}", kappa.Items, Exact(kappa.Observed), Exact(kappa.Chance), Exact(kappa.Value))),
        Alpha("uniform alpha", AlphaUniform),
        Alpha("overlap alpha", AlphaOverlap),
        .. (Dimensions ?? []).Select(dimension => Credited($"dimension {dimension.Axis}", dimension.Items, dimension.Credit, dimension.Value)),
        .. Boundary is { } boundary ? [Credited("boundary", boundary.Items, boundary.Credit, boundary.Value)] : Array.Empty<KnownValue>(),
    ];

    private static KnownValue Credited(string measure, int items, string credit, string? value) => new(measure, items, Exact(credit), null, Exact(value));

    private static Fraction? Exact(string? text) => KnownAnswers.Exact(text);

    private KnownValue Alpha(string measure, KnownAlpha? known) =>
        new(measure, Base.Items, Exact(known?.ObservedDisagreement), Exact(known?.ChanceDisagreement), Exact(known?.Value));
}

internal sealed record KnownBase(int Items, int SingleReading, int Undecided, int Replicated, int WholeMaterial);

internal sealed record KnownCredit(string Credit, string? Value);

internal sealed record KnownPrincipal(string Credit, int Items, string? Value, int Tied, int ChosenAgainstTied);

internal sealed record KnownKappa(IReadOnlyList<string> People, int Items, string Observed, string Chance, string? Value);

internal sealed record KnownAlpha(string ObservedDisagreement, string ChanceDisagreement, string? Value);

internal sealed record KnownDimension(string Axis, string Credit, int Items, string? Value, int WithoutValue);

internal sealed record KnownRemainder(int Items, string? Total, string? Partial, string? Principal);

internal sealed record KnownBoundary(int Tolerance, string Credit, int Items, string? Value, int Stale);
