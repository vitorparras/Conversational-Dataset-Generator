using System.Text.Json;
using Core.Host.Campaigning;
using Core.Persistence.Content.Measuring;

namespace Core.Host.Tests.Campaigning;

/// <summary>What was written of the readings of a campaign reaches the measures of the agreement whole, with what the campaign declared.</summary>
public sealed class CampaignReadingsMeasureTests
{
    private static readonly CampaignReading[] Readings =
    [
        Of(1, "ZQX-222", "created", "zqx-eixo/baixo"), Of(1, "ZQX-333", "accepted", "zqx-eixo/alto"),
        Of(2, "ZQX-222", "created", "zqx-eixo/alto") with { FirstOccurrence = 1 }, Of(2, "ZQX-333", "corrected", "zqx-eixo/alto") with { FirstOccurrence = 1 },
        Of(null, "ZQX-222", "created"),
    ];

    [Fact]
    public void EachPartWrittenIsMeasured()
    {
        var measured = CampaignReadingsMeasure.Measure(new CampaignReadings(Readings, ["zqx-eixo/baixo", "zqx-eixo/alto"], Suggestion: true, EveryReplicated: true));

        using var results = JsonDocument.Parse(measured.Results);
        var (all, suggestion) = (results.RootElement.GetProperty("all"), results.RootElement.GetProperty("suggestion"));
        var counted = all.GetProperty("observed").GetProperty("base");
        Assert.Equal((2, 1, "every"), (counted.GetProperty("items").GetInt32(), counted.GetProperty("whole_material").GetInt32(), counted.GetProperty("replicated_counting").GetString()));
        Assert.Contains("zqx-eixo", all.GetProperty("dimensions").GetRawText(), StringComparison.Ordinal);
        Assert.Equal(
            (true, 1, 1, 2),
            (suggestion.GetProperty("offered").GetBoolean(), suggestion.GetProperty("accepted").GetInt32(), suggestion.GetProperty("corrected").GetInt32(), suggestion.GetProperty("created").GetInt32()));
        Assert.Equal(6, measured.DecimalPlaces);
        Assert.Matches("^[0-9a-f]{64}$", measured.BaseDigest);
    }

    [Fact]
    public void ReplicatedItemIsCountedOnceUnlessEveryOneIsAskedFor()
    {
        using var once = JsonDocument.Parse(CampaignReadingsMeasure.Measure(new CampaignReadings(Readings, ["zqx-eixo/baixo", "zqx-eixo/alto"], Suggestion: false, EveryReplicated: false)).Results);

        var counted = once.RootElement.GetProperty("all").GetProperty("observed").GetProperty("base");
        Assert.Equal((1, 1, "once"), (counted.GetProperty("items").GetInt32(), counted.GetProperty("replicated").GetInt32(), counted.GetProperty("replicated_counting").GetString()));
        Assert.False(once.RootElement.GetProperty("suggestion").GetProperty("offered").GetBoolean());
    }

    // The two items are read alike but for the dimension of the first.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void DivergedAreTheOnesThatDifferInWhatTheCampaignCounts(bool axes, int diverged)
    {
        var readings = new CampaignReadings(Readings, ["zqx-eixo/baixo", "zqx-eixo/alto"], Suggestion: true, EveryReplicated: true) { Counted = new CountedInDivergence(Categories: true, Principal: true, axes) };

        Assert.Equal(diverged, CampaignReadingsMeasure.Measure(readings).Diverged);
    }

    private static CampaignReading Of(long? item, string person, string provenance, params string[] axes) =>
        new(item, person, provenance) { Categories = ["zqx-cat-a"], Principal = "zqx-cat-a", PrincipalDerived = false, AxisValues = axes };
}
