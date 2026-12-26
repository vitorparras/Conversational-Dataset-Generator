using Core.Persistence.Content.Opinions;

namespace Core.Persistence.Content.Exporting;

/// <summary>What is recorded of a campaign at one moment, for the rule of what leaves.</summary>
/// <param name="Domain">The name of its domain.</param>
/// <param name="Version">The version of the taxonomy it was opened under.</param>
/// <param name="OpenReports">The reports of personal data still open on its items.</param>
/// <param name="StaleSpans">The annotations of a span left behind by a new text.</param>
public sealed record ExportFacts(string Domain, string Version, int OpenReports, int StaleSpans)
{
    /// <summary>The last opinion on the campaign; none when none was given.</summary>
    public KeptOpinion? Opinion { get; init; }

    /// <summary>Whether that opinion is of the set as it is now.</summary>
    public bool OpinionIsCurrent { get; init; }

    /// <summary>The version of the campaign and every other one its annotations name.</summary>
    public required IReadOnlyList<ExportedVersion> Versions { get; init; }

    /// <summary>Every item of the campaign.</summary>
    public required IReadOnlyList<ExportedItem> Items { get; init; }
}
