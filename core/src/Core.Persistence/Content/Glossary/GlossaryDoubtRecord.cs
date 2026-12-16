namespace Core.Persistence.Content.Glossary;

/// <summary>One time a term was asked about.</summary>
/// <param name="Id">The identifier of the doubt.</param>
/// <param name="ItemId">The item the term was read in.</param>
/// <param name="RaisedAt">When, by the clock of the database.</param>
public sealed record GlossaryDoubtRecord(long Id, long ItemId, DateTimeOffset RaisedAt);
