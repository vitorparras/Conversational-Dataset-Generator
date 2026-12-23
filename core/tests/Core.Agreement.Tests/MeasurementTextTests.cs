using System.Text.Json;

namespace Core.Agreement.Tests;

/// <summary>What is kept of a campaign measured, and the digest of what it was measured over (docs/requisitos/013-concordancia-comparavel.md).</summary>
public sealed class MeasurementTextTests
{
    private static readonly MeasuredAxis Tone = new("tone", ["low", "high"]);

    private static readonly ItemReading[] Campaign =
    [
        Valued(1, "P1", "a", "b"), Valued(1, "P2", "b", "a"), Valued(2, "P1", "a"), Valued(2, "P2", "a"), Valued(3, "P1", "a"), Valued(3, "P2", "b"),
        Valued(3, "P1", "a") with { Item = null }, Valued(3, "P1", "b") with { Item = null },
    ];

    [Fact]
    public void OrderOfTheReadingsGivesTheSameBytes()
    {
        ItemReading[] reversed = [.. Campaign.Reverse()];

        Assert.Equal((Text(Campaign), ReadingsDigest.Of(Campaign)), (Text(reversed), ReadingsDigest.Of(reversed)));
    }

    [Fact]
    public void ValueIsRoundedOnceToSixPlaces()
    {
        using var kept = JsonDocument.Parse(Text(Campaign));

        var observed = kept.RootElement.GetProperty("all").GetProperty("observed").GetProperty("total");
        Assert.Equal(("0.666667", "2", 3), (observed.GetProperty("value").GetRawText(), observed.GetProperty("credit").GetRawText(), observed.GetProperty("items").GetInt32()));
    }

    [Fact]
    public void ValueBelowZeroIsRoundedToTheNearest()
    {
        ItemReading[] readings =
        [
            Valued(1, "P1", "a"), Valued(1, "P2", "b"), Valued(2, "P1", "b"), Valued(2, "P2", "a"),
            Valued(3, "P1", "a"), Valued(3, "P2", "a"), Valued(4, "P1", "a"), Valued(4, "P2", "a"),
        ];

        using var kept = JsonDocument.Parse(Text(readings));

        Assert.Equal("-0.333333", kept.RootElement.GetProperty("all").GetProperty("kappa")[0].GetProperty("value").GetRawText());
    }

    [Fact]
    public void ValueThatDoesNotExistIsKeptAsNone()
    {
        using var kept = JsonDocument.Parse(Text(Valued(1, "P1", "a")));

        Assert.Equal(JsonValueKind.Null, kept.RootElement.GetProperty("all").GetProperty("observed").GetProperty("total").GetProperty("value").ValueKind);
    }

    [Fact]
    public void WhatIsReadBackGivesTheSameText()
    {
        ItemReading[] readings =
        [
            .. Campaign.Where(reading => reading.Item is not null), Valued(4, "P1", "b"), Valued(4, "P2", "b"), Valued(5, "P1", "a", "b"), Valued(5, "P2", "a"),
            Valued(1, "P1", "a") with { SecondPass = true }, Valued(6, "P1", "a") with { Provenance = ReadingProvenance.Accepted },
        ];
        var text = MeasurementText.Of(CampaignMeasure.Of(
            readings, new CampaignConventions(ReplicatedCounting.Every, [Tone], SuggestionOffered: true) { Categories = ["a", "b", "c"], Returning = new Dictionary<string, int> { ["P1"] = 2 } }));

        Assert.Equal(text, MeasurementText.Of(MeasurementText.Parse(text)));
    }

    [Fact]
    public void TextKeptBeforeTheDiagnosisIsRead()
    {
        var measured = CampaignMeasure.Of(Campaign, new CampaignConventions(ReplicatedCounting.Once, [Tone], SuggestionOffered: true));
        var text = MeasurementText.Of(measured with { Diagnosis = null }).Replace(",\"diagnosis\":null", "", StringComparison.Ordinal);

        Assert.DoesNotContain("diagnosis", text, StringComparison.Ordinal);
        Assert.Equal((null, 3), (MeasurementText.Parse(text).Diagnosis, MeasurementText.Parse(text).All.Observed.Base.Items));
    }

    [Fact]
    public void TextOfNoMeasurementIsRefused()
    {
        var refused = Assert.Throws<JsonException>(() => MeasurementText.Parse("null"));

        Assert.Equal("The text is of no measurement.", refused.Message);
    }

    [Fact]
    public void DigestKeptBeforeIsStillTheOneOfTheSameReadings()
    {
        // Worked out apart from the code: the SHA-256 of the readings in JSON, by item, person and text. Another would make every measurement kept look like one of another base.
        Assert.Equal("14b2630b0aa5328d862bc2e624cb508567f0315344ced7ed19ad2f149e5fa547", ReadingsDigest.Of(Campaign));
    }

    [Fact]
    public void AnyReadingThatDiffersGivesAnotherDigest()
    {
        var reading = Valued(1, "P1", "a", "b");
        ItemReading[] others =
        [
            reading with { Item = 2 }, reading with { Item = null }, reading with { Person = "P2" }, reading with { Categories = ["a"] }, reading with { Principal = "b" },
            reading with { PrincipalDerived = true }, reading with { FirstOccurrence = 2 }, reading with { Dimensions = new Dictionary<string, string> { ["tone"] = "high" } },
            reading with { Provenance = ReadingProvenance.Accepted }, reading with { Span = new ReadingSpan(0, 1, Stale: false) }, reading with { SecondPass = true },
        ];

        var digests = others.Select(other => ReadingsDigest.Of([other])).Append(ReadingsDigest.Of([reading])).Append(ReadingsDigest.Of([])).ToList();

        Assert.Equal(others.Length + 2, digests.Distinct().Count());
        Assert.All(digests, digest => Assert.Matches("^[0-9a-f]{64}$", digest));
    }

    [Fact]
    public void WhatMeasuresTheSameGivesTheSameDigest()
    {
        var reading = Valued(1, "P1", "a", "b");

        Assert.Equal(ReadingsDigest.Of([reading]), ReadingsDigest.Of([reading with { Categories = ["b", "a"] }]));
        Assert.Equal(ReadingsDigest.Of([reading]), ReadingsDigest.Of([reading with { FirstOccurrence = 1 }]));
    }

    private static string Text(params ItemReading[] readings) =>
        MeasurementText.Of(CampaignMeasure.Of(readings, new CampaignConventions(ReplicatedCounting.Once, [Tone], SuggestionOffered: true)));

    private static ItemReading Valued(long item, string person, params string[] categories) =>
        Readings.Of(item, person, categories) with { Dimensions = new Dictionary<string, string> { ["tone"] = "low" } };
}
