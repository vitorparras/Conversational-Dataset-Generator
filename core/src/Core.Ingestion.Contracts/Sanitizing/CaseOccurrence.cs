namespace Core.Ingestion.Contracts.Sanitizing;

/// <summary>What the language service finds in the text of a case, as it answers it.</summary>
/// <param name="Start">The first code point.</param>
/// <param name="End">The code point after the last.</param>
/// <param name="Kind">The kind of entity.</param>
/// <param name="PartOfSpeech">The class of the word.</param>
/// <param name="SyntacticRole">Its role in the sentence.</param>
public sealed record CaseOccurrence(int Start, int End, string Kind, string PartOfSpeech, string SyntacticRole);
