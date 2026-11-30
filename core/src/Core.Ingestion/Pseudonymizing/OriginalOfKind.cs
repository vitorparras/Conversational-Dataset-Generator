namespace Core.Ingestion.Pseudonymizing;

/// <summary>A name new to a message of a conversation rerun (issue 958): its original and the kind of its marker, so that a place never takes the marker of a person.</summary>
/// <param name="Original">The original of the name.</param>
/// <param name="Kind">The kind of the marker it takes.</param>
public sealed record OriginalOfKind(string Original, MarkerKind Kind)
{
    /// <summary>The kind only: the original is what the map exists to keep out of sight.</summary>
    public override string ToString() => $"OriginalOfKind {{ Kind = {Kind} }}";
}
