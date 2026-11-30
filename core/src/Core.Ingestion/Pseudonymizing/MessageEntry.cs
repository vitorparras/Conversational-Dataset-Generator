namespace Core.Ingestion.Pseudonymizing;

/// <summary>An entry of the map of a message of a conversation rerun (issue 958), as the map holds it.</summary>
/// <param name="Marker">The marker written in place of the original.</param>
/// <param name="Kind">The kind of the marker.</param>
/// <param name="Original">The original the marker replaced; for the author of the message, its name.</param>
/// <param name="Author">Whether the entry stands for the author of the message.</param>
public sealed record MessageEntry(string Marker, MarkerKind Kind, string Original, bool Author)
{
    /// <summary>The marker only: the original is what the map exists to keep out of sight.</summary>
    public override string ToString() => $"MessageEntry {{ Marker = {Marker} }}";
}
