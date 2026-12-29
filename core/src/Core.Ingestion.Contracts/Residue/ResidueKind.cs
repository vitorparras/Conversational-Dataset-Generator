namespace Core.Ingestion.Contracts.Residue;

/// <summary>What the audit of residue may find in what is about to leave.</summary>
public enum ResidueKind
{
    /// <summary>A document number, a bank account, a plate or a device identifier.</summary>
    Document = 0,

    /// <summary>A telephone or an electronic address.</summary>
    Contact = 1,

    /// <summary>A name the reversal map of the conversation holds, still written in clear, or the part of one that is left beside the marker of a contact.</summary>
    MapName = 2,

    /// <summary>What may be a name: a word the language service takes for one, and that is no marker, or a name of the map that is a single word, split by a space.</summary>
    SuspectedName = 3,

    /// <summary>A date the sanitization left, or what may be one.</summary>
    Date = 4,

    /// <summary>A holiday or a named event, which anchors the text in the calendar.</summary>
    Holiday = 5,

    /// <summary>A year alone.</summary>
    Year = 6,
}
