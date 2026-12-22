namespace Core.Persistence.Content.Assigning;

/// <summary>How an item is in the queue of a person. The numbers are the ones the statement that reads it gives.</summary>
public enum ItemReach
{
    /// <summary>It is not in it: never assigned to them, or recorded by them.</summary>
    None = 0,

    /// <summary>They recorded it, and it is open only for the whole material they left marked on it.</summary>
    ForTheWhole = 1,

    /// <summary>They have not recorded it.</summary>
    FirstReading = 2,

    /// <summary>It came back to them after the interval of the campaign.</summary>
    SecondReading = 3,
}
