namespace Core.Agreement.Tests;

/// <summary>The measures applied to the synthetic set (docs/requisitos/016-metricas-recalculaveis.md).</summary>
public sealed class KnownAnswerTests
{
    public static TheoryData<string> Cases() => [.. KnownAnswers.Names];

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryMeasureGivesTheKnownValue(string name)
    {
        var known = KnownAnswers.Of(name);

        var measured = known.MeasuredValues();

        Assert.Equal(known.Expected.Values(), measured);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryExclusionIsCountedByItsReason(string name)
    {
        var known = KnownAnswers.Of(name);

        var measured = known.Measured();

        var (expected, principal) = (known.Expected.Base, known.Expected.Principal);
        Assert.Equal(
            (new AgreementBase(known.Counting, expected.Items, expected.SingleReading, expected.Undecided, expected.Replicated, expected.WholeMaterial), principal.Tied, principal.ChosenAgainstTied),
            (measured.Base, measured.Principal.Tied, measured.Principal.ChosenAgainstTied));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void WhatLacksAValueOrIsStaleIsCounted(string name)
    {
        var known = KnownAnswers.Of(name);

        var (dimensions, boundary) = (known.MeasuredDimensions(), known.MeasuredBoundary());

        Assert.Equal((known.Expected.Dimensions ?? []).Select(dimension => dimension.WithoutValue), dimensions.Axes.Select(result => result.WithoutValue));
        Assert.Equal(known.Expected.Boundary?.Stale, boundary?.Stale);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void WithoutTheAcceptedSuggestionsTheKnownValueIsLeft(string name)
    {
        var known = KnownAnswers.Of(name);

        var measured = known.MeasuredWhole().WithoutAccepted.Observed;

        var left = known.Expected.Remainder();
        Assert.Equal(
            (left.Items, KnownAnswers.Exact(left.Total), KnownAnswers.Exact(left.Partial), KnownAnswers.Exact(left.Principal)),
            (measured.Base.Items, measured.Total.Value, measured.Partial.Value, measured.Principal.Observed.Value));
    }
}
