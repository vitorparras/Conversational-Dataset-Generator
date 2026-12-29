using Core.Host.Screens;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Releasing;

/// <summary>The filter of the list of the exports, as it is in the address and goes back to its fields.</summary>
/// <param name="From">The first day they were asked for; empty for any.</param>
/// <param name="Until">The last day; empty for any.</param>
/// <param name="Standing">Where they stand; empty for any.</param>
/// <param name="Mark">The mark of a copy, as it was typed.</param>
public sealed record ReleaseFilter(string From = "", string Until = "", string Standing = "", string Mark = "")
{
    internal const string FromKey = "de";

    internal const string UntilKey = "ate";

    internal const string StandingKey = "situacao";

    internal const string MarkKey = "marca";

    /// <summary>The standing that is not one of the request: its file was taken.</summary>
    internal const string Delivered = "Delivered";

    internal bool IsInUse => From.Length > 0 || Until.Length > 0 || Standing.Length > 0 || Mark.Length > 0;

    /// <summary>What the server refuses of the two days.</summary>
    internal EventsScreen.Problem Problem => Interval.Problem;

    /// <summary>What the list keeps by it. The mark is compared without the spaces and the signs that copying it may add.</summary>
    internal ExportFilter Kept => new()
    {
        Start = From.Length > 0 ? Interval.Start : null,
        End = Until.Length > 0 ? Interval.End : null,
        Standing = Enum.TryParse<ExportRequestStanding>(Standing, out var standing) ? standing : null,
        IsDelivered = Standing == Delivered,
        Mark = Mark.Length > 0 ? string.Concat(Mark.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant() : null
    };

    // A day left empty bounds nothing, so the farthest one stands for it only while the two are compared.
    private (DateTimeOffset Start, DateTimeOffset End, EventsScreen.Problem Problem) Interval =>
        EventsScreen.IntervalOf(From.Length > 0 ? From : "0001-01-01", Until.Length > 0 ? Until : "9999-12-30");

    internal static ReleaseFilter Of(IQueryCollection query)
    {
        var standing = query[StandingKey].ToString();
        return new ReleaseFilter(
            query[FromKey].ToString(),
            query[UntilKey].ToString(),
            standing == Delivered || Enum.GetNames<ExportRequestStanding>().Contains(standing, StringComparer.Ordinal) ? standing : "",
            query[MarkKey].ToString().Trim());
    }
}
