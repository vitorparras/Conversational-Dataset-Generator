namespace Core.Persistence.Content.Glossary;

/// <summary>A doubt about to be raised: the word, the item it was cut from and the clearance of the text it was cut on.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Clearance">The clearance of the text the word was cut from, as it was read before the text.</param>
/// <param name="Term">The word, as the system cut it.</param>
public sealed record NewGlossaryDoubt(long ItemId, long Clearance, string Term);
