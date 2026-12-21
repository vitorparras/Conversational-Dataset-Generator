namespace Core.Persistence.Custody;

/// <summary>An event of access as the audit sees it: who, when, about what and why, by identifiers and closed names; no word of the material and no identity revealed.</summary>
/// <param name="At">When it happened.</param>
/// <param name="Person">The name of the person who acted; null for the system.</param>
/// <param name="Domain">The name of the domain of its item; null when the item is of none or the chain does not say.</param>
/// <param name="Step">What happened.</param>
/// <param name="Reason">Why, by its closed name.</param>
/// <param name="Item">What it is about.</param>
public sealed record AccessEvent(DateTimeOffset At, string? Person, string? Domain, CustodyStep Step, CustodyReason Reason, CustodyItem Item)
{
    /// <summary>The template of the route refused, without its keys; only for the refusal of a route.</summary>
    public string? Route { get; init; }

    /// <summary>The term of the grant the reading happened under, as it was that day; null when there was none.</summary>
    public string? Term { get; init; }

    /// <summary>The name of the person a grant is of; only for a grant and its revocation.</summary>
    public string? Grantee { get; init; }

    /// <summary>The item of the text a report is about; only for a report of personal data and its decision.</summary>
    public long? ReportedItem { get; init; }

    /// <summary>The code of the campaign that was looked up, never whose it is; only for the lookup of a code.</summary>
    public string? Label { get; init; }
}
