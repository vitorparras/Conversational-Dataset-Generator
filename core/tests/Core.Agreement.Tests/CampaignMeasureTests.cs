namespace Core.Agreement.Tests;

/// <summary>What a campaign measured whole says with and without the suggestions accepted (docs/requisitos/010-sugestao-nao-e-anotacao.md).</summary>
public sealed class CampaignMeasureTests
{
    private static readonly ItemReading[] Campaign =
    [
        From(1, "P1", ReadingProvenance.Accepted, "a"), From(1, "P2", ReadingProvenance.Accepted, "a"),
        From(2, "P1", ReadingProvenance.Accepted, "a"), From(2, "P2", ReadingProvenance.Created, "a"),
        From(3, "P1", ReadingProvenance.Created, "a"), From(3, "P2", ReadingProvenance.Corrected, "b"),
        From(4, "P1", ReadingProvenance.Created, "a"),
        From(5, "P1", ReadingProvenance.Accepted, "a") with { Item = null },
    ];

    [Fact]
    public void AcceptedSuggestionsLeaveTheSecondResult()
    {
        var measured = Measure(offered: true, Campaign);

        var (all, without) = (measured.All.Observed, measured.WithoutAccepted.Observed);
        Assert.Equal((3, 1, Fraction.Of(2, 3)), (all.Base.Items, all.Base.SingleReading, all.Total.Value));
        Assert.Equal((1, 2, Fraction.Of(0, 1)), (without.Base.Items, without.Base.SingleReading, without.Total.Value));
        Assert.Equal(1, measured.Suggestion.OnlyAccepted);
        Assert.Equal((3, 1), (measured.All.Alpha.Base.Items, measured.WithoutAccepted.Alpha.Base.Items));
    }

    [Fact]
    public void CampaignWithoutSuggestionSaysSo()
    {
        var measured = Measure(offered: false, From(1, "P1", ReadingProvenance.Created, "a"), From(1, "P2", ReadingProvenance.Created, "b"));

        Assert.Equal(new SuggestionUse(Offered: false, Accepted: 0, Corrected: 0, Created: 2, OnlyAccepted: 0), measured.Suggestion);
        Assert.Equal((null, null, null), (measured.Suggestion.AcceptedRate, measured.Suggestion.CorrectedRate, measured.Suggestion.CreatedRate));
        Assert.Equal(measured.All.Observed, measured.WithoutAccepted.Observed);
    }

    [Fact]
    public void AcceptanceRateTellsTheThreeProvenances()
    {
        var use = Measure(offered: true, Campaign).Suggestion;

        Assert.Equal((3, 1, 3, 7), (use.Accepted, use.Corrected, use.Created, use.Readings));
        Assert.Equal((Fraction.Of(3, 7), Fraction.Of(1, 7), Fraction.Of(3, 7)), (use.AcceptedRate, use.CorrectedRate, use.CreatedRate));
    }

    [Fact]
    public void CampaignNobodyReadHasNoRate() => Assert.Null(Measure(offered: true).Suggestion.AcceptedRate);

    [Fact]
    public void EveryItemReadIsToldByHowManyReadIt() =>
        Assert.Equal([new ItemsOfReadings(1, 1), new ItemsOfReadings(2, 3)], Measure(offered: true, Campaign).People);

    private static CampaignMeasurement Measure(bool offered, params ItemReading[] readings) =>
        CampaignMeasure.Of(readings, new CampaignConventions(ReplicatedCounting.Once, [], offered));

    private static ItemReading From(long item, string person, ReadingProvenance provenance, string category) => Readings.Of(item, person, category) with { Provenance = provenance };
}
