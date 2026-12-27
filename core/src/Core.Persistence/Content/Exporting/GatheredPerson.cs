namespace Core.Persistence.Content.Exporting;

/// <summary>Who annotates in a campaign, by code, and whether an item was taken from them before it closed.</summary>
public sealed record GatheredPerson(string Code, bool HasLeft);
