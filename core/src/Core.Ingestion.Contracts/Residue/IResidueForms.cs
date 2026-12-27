namespace Core.Ingestion.Contracts.Residue;

/// <summary>The forms the sanitization removes, read by the export in what is about to leave.</summary>
public interface IResidueForms
{
    /// <summary>The documents, contacts, dates, holidays and years still in the text, in order.</summary>
    /// <param name="text">The text to read.</param>
    IReadOnlyList<ResidueSpan> Find(string text);

    /// <summary>The runs of letters and of digits of the text, in order, without the markers the core itself writes.</summary>
    /// <param name="text">The text to read.</param>
    IReadOnlyList<ResidueWord> Words(string text);
}
