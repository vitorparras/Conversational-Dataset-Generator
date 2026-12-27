namespace Core.Persistence.Content.Exporting;

/// <summary>Where a request to export stands, by the clock of the database.</summary>
public enum ExportRequestStanding
{
    /// <summary>Nobody decided on it.</summary>
    Waiting,

    /// <summary>It was approved, and the approval still holds.</summary>
    Approved,

    /// <summary>It was approved, and the approval ran out.</summary>
    Expired,

    /// <summary>It was refused.</summary>
    Refused,
}
