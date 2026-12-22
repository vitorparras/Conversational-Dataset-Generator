namespace Core.Persistence.Content.Measuring;

/// <summary>A measurement kept, with everything its numbers depend on and no word of the material.</summary>
/// <param name="Id">The measurement.</param>
/// <param name="Base">What was declared about it.</param>
public sealed record Measurement(long Id, MeasurementBase Base)
{
    /// <summary>How many items the campaign has.</summary>
    public required int Items { get; init; }

    /// <summary>How many items the pairs could be drawn from when the campaign opened.</summary>
    public required int Pairable { get; init; }

    /// <summary>The annotations left out for being a correction or a second reading of the same person.</summary>
    public required int LaterReadings { get; init; }

    /// <summary>The annotations of a stretch of an item, left out of every measure.</summary>
    public required int SpanReadings { get; init; }

    /// <summary>Every result, each with its denominator and what it left out, as it was kept.</summary>
    public required string Results { get; init; }

    /// <summary>The digest of the readings measured.</summary>
    public required string BaseDigest { get; init; }

    /// <summary>How many items read more than once the progress was telling when it was kept; none when it told no such count.</summary>
    public int? ReadTwice { get; init; }

    /// <summary>Whether every item of the campaign is of two people.</summary>
    public bool EveryoneTwice { get; init; }

    /// <summary>What it sits beside; none of one kept before this was.</summary>
    public MeasurementSurroundings? Beside { get; init; }

    /// <summary>When it was kept.</summary>
    public required DateTimeOffset MeasuredAt { get; init; }
}
