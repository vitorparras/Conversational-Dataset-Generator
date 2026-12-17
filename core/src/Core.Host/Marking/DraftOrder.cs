using System.Globalization;
using Core.Host.Screens;

namespace Core.Host.Marking;

/// <summary>
/// The order each page gave to its sendings of the draft, which the network does not keep: what the last one marked stands, and a late one adds only the items nothing after it showed, since each
/// sending brings the boxes of the block the page had then. Between two pages of the same opening, or a page and a form posted whole, the order is the one of arrival, since the person may go back to
/// the page before. It is used in the turn of the draft, one sending at a time.
/// </summary>
internal sealed class DraftOrder
{
    private const int LongestPage = 64;

    private readonly Dictionary<string, long> lastOf = [];

    private readonly Dictionary<long, Place?> shown = [];

    private MarkingForm.Marked? last;

    /// <summary>The place the sending says it has; none when it says none, or one that is not understood.</summary>
    internal static Place? PlaceOf(string? sent)
    {
        var parts = sent?.Split(':') ?? [];
        return parts is [{ Length: > 0 and <= LongestPage } page, var number] && long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? new(page, value) : null;
    }

    /// <summary>What stands once the sending arrived.</summary>
    /// <param name="place">The place the page gave the sending; none when it gave none, as the form posted whole, which comes after all that arrived.</param>
    /// <param name="given">What the sending marked.</param>
    /// <param name="seen">The items whose pieces the sending shows.</param>
    internal Taken Take(Place? place, MarkingForm.Marked given, HashSet<long> seen)
    {
        var late = place is not null && last is not null && lastOf.TryGetValue(place.Page, out var later) && later > place.Number;
        HashSet<long> current = late ? [.. seen.Where(item => !shown.TryGetValue(item, out var by) || (by is not null && by.Page == place!.Page && by.Number < place.Number))] : seen;
        foreach (var item in current)
        {
            shown[item] = place;
        }

        if (late)
        {
            return new(last!, current, Late: true);
        }

        if (place is not null)
        {
            lastOf[place.Page] = place.Number;
        }

        last = given;
        return new(given, current, Late: false);
    }

    /// <summary>Where a sending stands among those of its page.</summary>
    /// <param name="Page">What names the page, each time it is loaded a new one.</param>
    /// <param name="Number">The number of the sending in the page, later ones greater.</param>
    internal sealed record Place(string Page, long Number);

    /// <summary>What stands of the draft after a sending.</summary>
    /// <param name="Given">What the last sending marked.</param>
    /// <param name="Seen">The items whose pieces stand as this sending brought them.</param>
    /// <param name="Late">Whether a later sending of the page had arrived before.</param>
    internal sealed record Taken(MarkingForm.Marked Given, HashSet<long> Seen, bool Late);
}
