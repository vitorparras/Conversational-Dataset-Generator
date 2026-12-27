using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Core.Agreement;

/// <summary>What is kept of a campaign measured: the same measures always give the same text, with every value rounded here, once.</summary>
public static class MeasurementText
{
    /// <summary>The decimal places every value is kept with; a half goes away from zero.</summary>
    public const int Places = Fraction.Places;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower), new RoundedFraction() },
    };

    public static string Of(CampaignMeasurement measurement) => JsonSerializer.Serialize(measurement, Options);

    /// <summary>The measurement a text was made of, with every value as it was rounded and not as it was measured: enough to tell it, and not to measure from it.</summary>
    /// <exception cref="JsonException">The text is of no measurement.</exception>
    public static CampaignMeasurement Parse(string text) => JsonSerializer.Deserialize<CampaignMeasurement>(text, Options) ?? throw new JsonException("The text is of no measurement.");

    private sealed class RoundedFraction : JsonConverter<Fraction>
    {
        public override Fraction Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            Fraction.Of(new BigInteger(reader.GetDecimal() * (decimal)Fraction.Scale), Fraction.Scale);

        public override void Write(Utf8JsonWriter writer, Fraction value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Rounded());
    }
}
