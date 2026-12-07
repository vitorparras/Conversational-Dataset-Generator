using System.Text.Json;
using Core.Ingestion.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>Each option of the trail form, on options built at the call, since the ones the trail uses are built once per process.</summary>
public sealed class TrailJsonOptionsTests
{
    [Fact]
    public void FieldsAreWrittenInCamelCase() =>
        Assert.Equal(/*lang=json,strict*/ """{"rawLength":3,"name":"a"}""", JsonSerializer.Serialize(new TrailProbe(3, "a"), TrailJson.Create()));

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"rawLength":3,"name":"a","extra":1}""")]
    [InlineData(/*lang=json,strict*/ """{"rawLength":3}""")]
    [InlineData(/*lang=json,strict*/ """{"rawLength":3,"name":null}""")]
    [InlineData(/*lang=json*/ """{"rawLength":3,"rawLength":4,"name":"a"}""")]
    public void UnknownMissingNullOrRepeatedFieldIsRefused(string json) =>
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TrailProbe>(json, TrailJson.Create()));

    [Fact]
    public void MarkerIsWrittenByName() =>
        Assert.Equal("\"Document\"", JsonSerializer.Serialize(SanitizationMarker.Document, TrailJson.Create()));

    [Fact]
    public void MarkerWrittenAsANumberIsRefused() =>
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SanitizationMarker>("2", TrailJson.Create()));
}

internal sealed record TrailProbe(int RawLength, string Name);
