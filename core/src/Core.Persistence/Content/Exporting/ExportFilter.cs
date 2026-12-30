namespace Core.Persistence.Content.Exporting;

/// <summary>Which requests to export a list keeps; what is not given keeps them all.</summary>
public sealed record ExportFilter
{
    /// <summary>The first instant they were asked for at.</summary>
    public DateTimeOffset? Start { get; init; }

    /// <summary>The instant before which they were asked for.</summary>
    public DateTimeOffset? End { get; init; }

    /// <summary>Where they stand; one that was delivered stands in none of these.</summary>
    public ExportRequestStanding? Standing { get; init; }

    /// <summary>Whether only those delivered are kept, whatever the standing given.</summary>
    public bool IsDelivered { get; init; }

    /// <summary>The only one kept.</summary>
    public long? Request { get; init; }

    /// <summary>The mark of the file delivered, as the database keeps it.</summary>
    public string? Mark { get; init; }
}
