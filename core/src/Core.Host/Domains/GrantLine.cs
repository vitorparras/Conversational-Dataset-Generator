using System.Globalization;

namespace Core.Host.Domains;

/// <summary>A grant of the list of the domain, as the screen shows it: no content of material, only who, the function, the last day and the situation.</summary>
/// <param name="Id">The identifier of the grant, which the renewal and the revocation name.</param>
/// <param name="Grantee">The name of use of the person.</param>
/// <param name="Function">The function held in the domain.</param>
/// <param name="LastDay">The last day the grant is valid.</param>
/// <param name="Situation">In force, ending soon, expired or revoked, as of now.</param>
/// <param name="RevokedOn">The day it was revoked; none when it was not.</param>
/// <param name="Purpose">The purpose the grant declared; none for a grant from before it.</param>
/// <param name="Term">The reference to the term; none for a grant from before it.</param>
public sealed record GrantLine(long Id, string Grantee, string Function, DateOnly LastDay, GrantSituation Situation, DateOnly? RevokedOn, string? Purpose, string? Term)
{
    /// <summary>Whether the grant is in force, ending soon or not, which is when it is renewed or revoked.</summary>
    internal bool InForce => Situation is GrantSituation.InForce or GrantSituation.EndsSoon;

    /// <summary>A day as the screens write it.</summary>
    internal static string Shown(DateOnly day) => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>The last day of a grant that ends at the instant given, which is the start of the day after it.</summary>
    internal static DateOnly LastDayOf(DateTimeOffset expires) => DateOnly.FromDateTime(expires.UtcDateTime).AddDays(-1);
}
