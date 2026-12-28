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
}
