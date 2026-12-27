namespace Core.Export;

/// <summary>What is recorded of a campaign at one moment, as the rule of what leaves takes it.</summary>
/// <param name="Version">The version of the taxonomy the campaign was opened under, which is the one it leaves under.</param>
/// <param name="Opinion">How the last opinion stands.</param>
/// <param name="Items">Every item of the campaign.</param>
public sealed record ExportStanding(string Version, OpinionStanding Opinion, IReadOnlyList<ExportItem> Items)
{
    /// <summary>The versions the readings were made under, the one of the campaign always among them.</summary>
    public required IReadOnlyList<ExportVersion> Versions { get; init; }

    /// <summary>How the shift of the dates of the domain stands.</summary>
    public required ShiftStanding Shift { get; init; }

    /// <summary>The steps of the sanitization that the synthetic set, which leaves with the export, does not show.</summary>
    public required IReadOnlyList<string> StepsWithoutACase { get; init; }

    /// <summary>The codes of the items still waiting for a reading or for a resolution.</summary>
    public IReadOnlyList<string> Pending { get; init; } = [];

    /// <summary>The reports of personal data still open on the items.</summary>
    public int OpenReports { get; init; }

    /// <summary>The items whose text is held until it is sanitized again.</summary>
    public int HeldTexts { get; init; }

    /// <summary>The annotations of a span left behind by a new text, which stay out.</summary>
    public int StaleSpans { get; init; }
}
