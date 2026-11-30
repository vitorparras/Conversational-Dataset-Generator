using Core.Ingestion.Deciding;

namespace Core.Ingestion.Pseudonymizing;

/// <summary>A message of a conversation as the rerun opened it (issue 958): the item, its position among the texts asked, its raw text, its occurrences and the entries of its map.</summary>
/// <param name="ItemId">The item of the message.</param>
/// <param name="Position">Its position among the texts asked, in the order the messages came in.</param>
/// <param name="Raw">Its raw text.</param>
/// <param name="Stored">Its occurrences, as the steps read them; none when they did not open or were never decided.</param>
/// <param name="Map">The entries of its map.</param>
public sealed record MessageText(long ItemId, int Position, string Raw, IReadOnlyList<DecidedOccurrence>? Stored, IReadOnlyList<MessageEntry> Map)
{
    /// <summary>The author of the message, the original of the first entry of its map that stands for an author; none when no entry does.</summary>
    public string? Author => Map.FirstOrDefault(entry => entry.Author)?.Original;

    /// <summary>The item and the position; never a text.</summary>
    public override string ToString() => $"MessageText {{ ItemId = {ItemId}, Position = {Position} }}";
}
