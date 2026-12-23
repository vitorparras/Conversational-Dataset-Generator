using System.Text.Json;

namespace Core.Agreement;

/// <summary>The opinion on the set a campaign made: what was checked, each with its answer, and the counts behind it. It says yes only when every check does.</summary>
public sealed record Readiness
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, IgnoreReadOnlyProperties = true };

    /// <summary>The campaign is closed.</summary>
    public bool Closed { get; init; }

    /// <summary>Every item has the readings the campaign asked.</summary>
    public bool EveryReading { get; init; }

    /// <summary>No divergence waits for the arbitration.</summary>
    public bool NoneOpen { get; init; }

    /// <summary>Every item left out is counted under a reason.</summary>
    public bool EveryReason { get; init; }

    /// <summary>The last measurement is of the readings as they are.</summary>
    public bool Measured { get; init; }

    public ReadinessCounts Counts { get; init; } = new();

    /// <summary>The answer: it depends on no value of the agreement, which is told beside it.</summary>
    public bool IsReady => this is { Closed: true, EveryReading: true, NoneOpen: true, EveryReason: true, Measured: true };

    /// <summary>The text the opinion is kept as: codes, numbers and the answers.</summary>
    public string ToText() => JsonSerializer.Serialize(this, Options);

    /// <summary>The opinion a text was made of.</summary>
    /// <exception cref="JsonException">The text is of no opinion.</exception>
    public static Readiness Parse(string text) => JsonSerializer.Deserialize<Readiness>(text, Options) ?? throw new JsonException("The text is of no opinion.");
}
