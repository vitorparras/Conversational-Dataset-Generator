namespace Core.Persistence.Content.Glossary;

/// <summary>What one step of the check left of the entry it was about.</summary>
/// <param name="EntryId">The entry.</param>
/// <param name="State">The state it was left in; still being checked when there are items to look in.</param>
public sealed record GlossaryCheckStep(long EntryId, GlossaryEntryState State);
