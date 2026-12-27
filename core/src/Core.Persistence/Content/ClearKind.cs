namespace Core.Persistence.Content;

/// <summary>
/// What a column left in clear holds. No free text that comes from the material is left in clear: the state, the motive and the condition of a batch and the markers are words of a closed form
/// that the table checks, and any other text is protected, the pseudonymized one included (decision 0030). The one free text in clear is the file of the taxonomy, which is configuration.
/// </summary>
public enum ClearKind
{
    /// <summary>The identifier of a row or of the row it points to.</summary>
    Identifier = 0,

    /// <summary>The domain the row belongs to.</summary>
    Domain = 1,

    /// <summary>An instant.</summary>
    Moment = 2,

    /// <summary>A whole number the table checks: the number of the epoch whose secret wraps the key of a row (decision 0049), the position and the length of a message, in code points, or how many items the check of an entry of the glossary went through.</summary>
    Epoch = 4,

    /// <summary>The state a batch of ingestion, or an item of a rerun of the sanitization, is in: one of three words the table allows.</summary>
    Status = 5,

    /// <summary>
    /// A value the table checks by its form, never free text: a name of lowercase letters, digits and underscores (the motive of a rejection and the condition of origin of a batch)
    /// or an identifier or digest in lowercase hexadecimal (the submission and the digest of what it brought, which may begin with a digit and run to 64 characters),
    /// or the numbers of the items of a sample, in digits separated by commas, or the identifiers of a taxonomy, one per line, each optionally after another and a slash.
    /// </summary>
    Motive = 6,

    /// <summary>The number of the transaction that wrote a row, which the row policy compares with the transaction that reads.</summary>
    Transaction = 7,

    /// <summary>The list of the steps of a sanitization, one name of lowercase letters, digits and underscores with its version per line, which the table checks by form.</summary>
    Steps = 8,

    /// <summary>Whole numbers the table checks are not negative, one for each step of a sanitization, how many edits it made and never a position, or one for each count a measurement is weighed by.</summary>
    Counts = 9,

    /// <summary>A yes or no about the row: whether the marker of an item stands for an author, or whether a request to export leaves out what is stricter than its contract.</summary>
    Flag = 3,

    /// <summary>A day of the calendar, with no hour: the one a campaign stops on.</summary>
    Day = 10,

    /// <summary>The results of a measurement, an opinion on the set of a campaign, the counts of a request to export or what its check found: names of measures, codes and numbers in one text without a space or an accent, which the table checks by form.</summary>
    Measures = 11,

    /// <summary>The file of a version of the taxonomy, written by who keeps the installation and never taken from the material, which the table checks against the digest beside it.</summary>
    Taxonomy = 12,
}
