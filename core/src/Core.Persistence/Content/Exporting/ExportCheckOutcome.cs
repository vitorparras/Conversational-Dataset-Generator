namespace Core.Persistence.Content.Exporting;

/// <summary>How the check of a request ended; one with none is still to be checked.</summary>
public enum ExportCheckOutcome
{
    /// <summary>Nothing was found that stops the production.</summary>
    Clear = 0,

    /// <summary>Something was found that stops it.</summary>
    Blocked = 1,

    /// <summary>What would leave is no longer what was asked for, or may not leave anymore.</summary>
    Changed = 2,

    /// <summary>A text or a map did not open, or the check failed.</summary>
    Unread = 3,
}
