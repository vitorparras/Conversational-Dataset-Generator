namespace Core.Persistence.Content.Exporting;

/// <summary>A check a production of an export may stop at, by the number the database and the chain keep, in the order they are made.</summary>
public enum ExportRunCheck
{
    /// <summary>The chain is whole. Stopping here closes nothing, since a chain that broke records only its verification.</summary>
    Chain = 1,

    /// <summary>A seal that left the control of the database reaches the event of the approval.</summary>
    Seal = 2,

    /// <summary>The request is approved, the approval has not run out, and it was given to the set that is to leave.</summary>
    Request = 3,

    /// <summary>The opinion says ready of the set as it is.</summary>
    Opinion = 4,

    /// <summary>No report of personal data is open and no text is held.</summary>
    Reports = 5,

    /// <summary>Every label is one of the version of the campaign.</summary>
    Labels = 6,

    /// <summary>The contract covers the condition of everything that leaves.</summary>
    Condition = 7,

    /// <summary>The limits of the domain are declared and met.</summary>
    Floors = 8,

    /// <summary>The domain holds the shift of its dates, and it opens.</summary>
    Shift = 9,

    /// <summary>The audit finds nothing that stops the files as they would leave.</summary>
    Residue = 10,

    /// <summary>The synthetic set has a case for every step of the sanitization.</summary>
    Cases = 11,
}
