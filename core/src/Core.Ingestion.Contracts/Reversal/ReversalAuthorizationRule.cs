namespace Core.Ingestion.Contracts.Reversal;

/// <summary>
/// Who may authorize a request to reverse a marker, and until when (requirement 007): a person of the curation of the domain who is not who asked, so that no reversal rests on one
/// person alone, until a moment that has not come yet and at most the last day of the term asked, counted from the day of the authorization in universal time. The function is
/// looked at first, then who asked, then the term.
/// </summary>
public static class ReversalAuthorizationRule
{
    /// <summary>The judgment of the authorization.</summary>
    /// <param name="ask">Who asked, who authorizes and whether they hold the curation, until when, and now.</param>
    public static ReversalAuthorizationVerdict Judge(ReversalAuthorizationAsk ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        if (!ask.AuthorizerIsCuration)
        {
            return ReversalAuthorizationVerdict.NotCuration;
        }
        if (ask.AuthorizedBy == ask.RequestedBy)
        {
            return ReversalAuthorizationVerdict.OwnRequest;
        }
        if (ask.ValidUntil is not { } until)
        {
            return ReversalAuthorizationVerdict.Authorized;
        }
        if (until <= ask.Now)
        {
            return ReversalAuthorizationVerdict.TermInThePast;
        }
        return DayOf(until) > DayOf(ask.Now).AddDays(ask.TermDays) ? ReversalAuthorizationVerdict.LongerThanAsked : ReversalAuthorizationVerdict.Authorized;
    }

    private static DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(at.UtcDateTime);
}
