namespace Core.Ingestion.Pseudonymizing;

/// <summary>An item of a conversation rerun (issue 958), as the batch lays it out; no text.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Emptied">Whether it was emptied.</param>
/// <param name="MapId">The map it holds not emptied; none when it holds none.</param>
public sealed record ConversationItem(long ItemId, bool Emptied, long? MapId);
