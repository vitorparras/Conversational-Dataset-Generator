namespace Core.Persistence.Content.Glossary;

/// <summary>A term the glossary was asked about and does not answer yet, once for every time it was asked.</summary>
/// <param name="Term">The term, as it was written in the newest of its records.</param>
/// <param name="Records">The times it was asked, the newest first; at least one.</param>
public sealed record GlossaryDoubt(string Term, IReadOnlyList<GlossaryDoubtRecord> Records);
