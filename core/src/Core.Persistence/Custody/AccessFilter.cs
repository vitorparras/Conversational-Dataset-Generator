namespace Core.Persistence.Custody;

/// <summary>Which events of access the audit asks for: an interval, and optionally one person, one domain and the refusals alone, in a page the server cuts.</summary>
/// <param name="Start">The first moment of the interval, included.</param>
/// <param name="End">The moment the interval ends, excluded.</param>
public sealed record AccessFilter(DateTimeOffset Start, DateTimeOffset End)
{
    /// <summary>Only the events of the person of this name; null for anyone.</summary>
    public string? Person { get; init; }

    /// <summary>Only the events whose item is of the domain of this name; null for any.</summary>
    public string? Domain { get; init; }

    /// <summary>Only the refusals.</summary>
    public bool RefusalsOnly { get; init; }

    /// <summary>How many events of the newest to leave out.</summary>
    public int Skip { get; init; }

    /// <summary>How many events the page holds.</summary>
    public int Take { get; init; } = 50;
}
