using Core.Annotation;
using Core.Host.Campaigning;
using Core.Persistence.Content.Measuring;

namespace Core.Host.Tests.Campaigning;

/// <summary>The measurements the tests of the screens of the agreement draw, each made by the piece of production over readings of two people.</summary>
internal static class MeasurementCase
{
    internal const int Limit = 5;
    internal const int Reliable = 30;
    internal const string One = "ZQX-222";
    internal const string Other = "ZQX-333";
    internal const string A = "zqx-cat-a";
    internal const string B = "zqx-cat-b";
    internal const string C = "zqx-cat-c";

    internal static readonly NumberedCampaign Campaign = new(12, 2)
    {
        DomainId = 1,
        TaxonomyVersion = "zqx-2",
        Unit = "comment",
        Credit = "jaccard",
        Distance = "nominal",
        Suggestion = false,
    };

    /// <summary>The captions of two of the three categories, which the third goes without.</summary>
    internal static readonly Taxonomy InForce = new("zqx-2", [new TaxonomyCategory(A, "Zqx rótulo a", "zqx", [], [], "1"), new TaxonomyCategory(B, "Zqx rótulo b", "zqx", [], [], "2")], [], []);

    /// <summary>So many items from the first given on, each read by the two people as the given.</summary>
    internal static IEnumerable<CampaignReading> Items(int first, int count, string one, string other) =>
        Enumerable.Range(first, count).SelectMany(item => new[] { Read(item, One, one), Read(item, Other, other) });

    internal static CampaignReading Read(int item, string person, string category) =>
        new(item, person, "created") { Categories = [category], Principal = category, PrincipalDerived = false, AxisValues = [] };

    internal static MeasurementView View(params IEnumerable<CampaignReading>[] series) => Of(Campaign, series);

    /// <summary>The campaign measured once for each group of readings given, the first measured first.</summary>
    internal static MeasurementView Of(NumberedCampaign campaign, params IEnumerable<CampaignReading>[] series)
    {
        List<Measurement> kept = [.. series.Select((readings, index) => Kept(campaign, readings, index))];
        kept.Reverse();
        return new MeasurementView(campaign, ToldMeasurement.Of(kept, Limit), Reliable) { InForce = InForce };
    }

    /// <summary>The same measurements, each made when the progress told the given count of items read more than once, the first measured first.</summary>
    internal static MeasurementView After(MeasurementView view, params int[] readTwice) =>
        view with { Told = ToldMeasurement.Of([.. view.Told.Select((told, index) => told.Kept with { ReadTwice = readTwice[^(index + 1)] })], Limit) };

    private static Measurement Kept(NumberedCampaign campaign, IEnumerable<CampaignReading> readings, int index)
    {
        List<CampaignReading> read = [.. readings];
        var returning = read.Where(reading => reading.SecondPass).CountBy(reading => reading.Person).ToDictionary();
        var measured = CampaignReadingsMeasure.Measure(new CampaignReadings(read, [], campaign.Suggestion, EveryReplicated: false) { Categories = [A, B, C], Returning = returning });
        return new Measurement(index + 1, BaseOf(campaign))
        {
            Items = 0,
            Pairable = 0,
            LaterReadings = 0,
            SpanReadings = 0,
            Results = measured.Results,
            BaseDigest = measured.BaseDigest,
            MeasuredAt = new DateTimeOffset(2026, 12, 10 + index, 12, 0, 0, TimeSpan.Zero),
        };
    }

    private static MeasurementBase BaseOf(NumberedCampaign campaign) => new()
    {
        DomainId = campaign.DomainId,
        CampaignId = campaign.Id,
        TaxonomyVersion = campaign.TaxonomyVersion,
        Unit = campaign.Unit,
        EveryReplicated = false,
        Credit = campaign.Credit,
        Distance = campaign.Distance,
        Suggestion = campaign.Suggestion,
        DecimalPlaces = 6,
    };
}
