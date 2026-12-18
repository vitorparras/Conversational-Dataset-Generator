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

        var measured = known.Measured();

        var (total, partial, principal) = (known.Expected.Total, known.Expected.Partial, known.Expected.Principal);
        Assert.Equal(
            [
                (KnownAnswers.Exact(total.Credit), known.Expected.Base.Items, KnownAnswers.Exact(total.Value)),
                (KnownAnswers.Exact(partial.Credit), known.Expected.Base.Items, KnownAnswers.Exact(partial.Value)),
                (KnownAnswers.Exact(principal.Credit), principal.Items, KnownAnswers.Exact(principal.Value)),
            ],
            new[] { measured.Total, measured.Partial, measured.Principal.Observed }.Select(observed => ((Fraction?)observed.Credit, observed.Items, observed.Value)));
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
}
