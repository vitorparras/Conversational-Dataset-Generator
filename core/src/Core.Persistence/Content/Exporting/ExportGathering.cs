using Core.Persistence.Content.Reading;

namespace Core.Persistence.Content.Exporting;

/// <summary>How the gathering of an export ended: with everything or with nothing, and neither when there is no such campaign or nothing of it may leave.</summary>
public sealed record ExportGathering
{
    /// <summary>What was gathered; none when any text was missing.</summary>
    public GatheredContent? Content { get; init; }

    /// <summary>The code of the first item whose text could not be read, which stops it all.</summary>
    public string? Unread { get; init; }

    /// <summary>Why it could not; <see cref="ContentReadOutcome.Read" /> when the reading was recorded and the text, changed, no longer opens.</summary>
    public ContentReadOutcome? Reason { get; init; }
}
