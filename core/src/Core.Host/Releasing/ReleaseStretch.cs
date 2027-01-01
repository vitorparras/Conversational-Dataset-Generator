namespace Core.Host.Releasing;

/// <summary>What was found at a place of the files, opened for who approved the export only after the chain recorded the reading.</summary>
/// <param name="Text">What is written there; none when it could not be opened.</param>
/// <param name="IsNotRecorded">Whether the chain did not take the reading or the release.</param>
public sealed record ReleaseStretch(string? Text, bool IsNotRecorded = false)
{
    /// <summary>Whether it is in the text of an item, at the place of the finding, and so can be reported.</summary>
    public bool IsInText { get; init; }

    /// <summary>Whether the text of the item was written again while the report was sent, and so nothing was reported.</summary>
    public bool IsReplaced { get; init; }

    /// <summary>Whether it was not opened because the approval does not hold now.</summary>
    public bool IsUnapproved { get; init; }

    /// <summary>Without the text, which goes to no log.</summary>
    public override string ToString() => $"ReleaseStretch {{ IsOpen = {Text is not null}, IsNotRecorded = {IsNotRecorded} }}";
}
