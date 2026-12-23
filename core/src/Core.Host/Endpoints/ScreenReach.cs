using System.Diagnostics.CodeAnalysis;
using Core.Persistence.People;

namespace Core.Host.Endpoints;

/// <summary>
/// What the one who entered reaches by the access policy (006): the function they hold and the domains granted to them, read once for the request.
/// The route and the menu ask it the same question, so the menu never lists what the route would refuse. The administration of the system and the audit
/// hold no content and no axis of domain, and reach their screens by the function; the other functions reach a screen only with a domain granted, except a screen
/// marked to answer its functions with none, such as the list of batches, which the route opens by <see cref="Opens"/> and the menu still lists only with a domain.
/// </summary>
internal sealed class ScreenReach
{
    private static readonly IEnumerable<string> WithoutDomain = Enumerable.Repeat(PersonFunctions.Administration, 1).Append(PersonFunctions.Audit);

    private readonly string? function;

    internal ScreenReach(string? function, IEnumerable<string> granted)
    {
        ArgumentNullException.ThrowIfNull(granted);
        this.function = function;
        Granted = granted;
    }

    /// <summary>The reach of no function and no domain, which opens only the pages of everyone.</summary>
    internal static ScreenReach Nothing { get; } = new(function: null, DomainGrants.None);

    /// <summary>The reach of a session the gate has just ended, opened before a grant of the person was revoked: it opens nothing, and the gate sends back to the entry.</summary>
    internal static ScreenReach Ended { get; } = new(function: null, DomainGrants.None);

    /// <summary>The domains granted, which the selector of the header lists.</summary>
    internal IEnumerable<string> Granted { get; }

    /// <summary>The domain of work, one of the granted, whose function the reach holds; none with no domain granted.</summary>
    internal string? Active { get; init; }

    /// <summary>Whether the selector has just changed the domain of work in this request; choosing the one already of work is no change.</summary>
    internal bool Changed { get; init; }

    /// <summary>How many notices of the person were not read, which the header and the start say.</summary>
    internal int Unread { get; init; }

    /// <summary>
    /// Whether the password in force was set by another person, which leaves the person only the routes marked <see cref="ScreenAccess.BeforeChange"/> until they change it;
    /// the header then lists no domain and counts no notice, which the person does not reach.
    /// </summary>
    internal bool PasswordExpired { get; init; }

    /// <summary>Whether the screen of the mark given is reached; a route with no mark is not, and nothing but the change and the exit is while the password is expired.</summary>
    internal bool Reaches(ScreenAccess? access)
    {
        if (PasswordExpired)
        {
            return access is { AnswersBeforeChange: true };
        }

        if (access?.Functions is null)
        {
            return access is not null;
        }

        return Holds(access.Functions) && (Granted.Any() || WithoutDomain.Contains(function, StringComparer.Ordinal));
    }

    /// <summary>Whether the menu lists the screen of the mark given: it is reached, has an entry and is not one another screen leads the function to.</summary>
    internal bool Lists(ScreenAccess? access) => access?.Caption is not null && Reaches(access) && !Holds(access.UnlistedTo);

    /// <summary>Whether the route of the mark given answers: what <see cref="Reaches"/> says, or, for a screen that answers its functions with no domain granted, the function alone.</summary>
    internal bool Opens(ScreenAccess? access) => Reaches(access) || (!PasswordExpired && access is { WithoutGrant: true, Functions: { } functions } && Holds(functions));

    [MemberNotNullWhen(true, nameof(function))]
    private bool Holds(IEnumerable<string> functions) => function is not null && functions.Contains(function, StringComparer.Ordinal);
}
