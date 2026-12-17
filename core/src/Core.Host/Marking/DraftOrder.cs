using System.Globalization;
using Core.Host.Screens;

namespace Core.Host.Marking;

/// <summary>
/// The order each page gave to its sendings of the draft, which the network does not keep: what the last one marked stands, and a late one adds only the items nothing after it showed, since each
/// sending brings the boxes of the block the page had then. Between two pages, or a page and a form posted whole, the order is the one of arrival, since the person may go back to the page before.
/// Every opening of the person on the item shares it, so that a late sending finds what a page opened meanwhile marked. It is used in the turn of the draft, one sending at a time.
/// </summary>
internal sealed class DraftOrder
{
    private const int LongestPage = 64;

    private readonly Dictionary<string, long> lastOf = [];

    private readonly Dictionary<long, Place?> shown = [];

    private Dictionary<string, long> recordedOf = [];

    private (ReadItems Read, MarkingForm.Marked Given)? last;

    /// <summary>The place the sending says it has; none when it says none, or one that is not understood.</summary>
    internal static Place? PlaceOf(string? sent)
    {
        var parts = sent?.Split(':') ?? [];
        return parts is [{ Length: > 0 and <= LongestPage } page, var number] && long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? new(page, value) : null;
    }

    /// <summary>What stands once the sending arrived.</summary>
    /// <param name="place">The place the page gave the sending; none when it gave none, as the form posted whole, which comes after all that arrived.</param>
    /// <param name="read">What was read under the opening the sending came from.</param>
    /// <param name="given">What the sending marked.</param>
    /// <param name="seen">The items whose pieces the sending shows.</param>
    internal Taken Take(Place? place, ReadItems read, MarkingForm.Marked given, HashSet<long> seen)
    {
        if (place is not null && recordedOf.TryGetValue(place.Page, out var closed) && closed >= place.Number)
        {
            return new(read, given, [], Late: true, Recorded: true);
        }

        var late = place is not null && lastOf.TryGetValue(place.Page, out var later) && later > place.Number;
        HashSet<long> current = late ? [.. seen.Where(item => !shown.TryGetValue(item, out var by) || (by is not null && by.Page == place!.Page && by.Number < place.Number))] : seen;
        foreach (var item in current)
        {
            shown[item] = place;
        }

        if (late && last is { } standing)
        {
            return new(standing.Read, standing.Given, current, Late: true);
        }

        if (place is not null)
        {
            lastOf[place.Page] = place.Number;
        }

        last = (read, given);
        return new(read, given, current, Late: false);
    }

    /// <summary>The annotation was recorded, and the draft went with it: what is not after the last sending each page had made is of no draft any more.</summary>
    internal void Close()
    {
        recordedOf = new(lastOf);
        shown.Clear();
    }

    /// <summary>Where a sending stands among those of its page.</summary>
    /// <param name="Page">What names the page, each time it is loaded a new one.</param>
    /// <param name="Number">The number of the sending in the page, later ones greater.</param>
    internal sealed record Place(string Page, long Number);

    /// <summary>What stands of the draft after a sending.</summary>
    /// <param name="Read">What was read under the opening of the last sending.</param>
    /// <param name="Given">What the last sending marked.</param>
    /// <param name="Seen">The items whose pieces stand as this sending brought them.</param>
    /// <param name="Late">Whether the page had made this sending, or a later one, before what stands.</param>
    /// <param name="Recorded">Whether the annotation was recorded since, so that this sending is of no draft.</param>
    internal sealed record Taken(ReadItems Read, MarkingForm.Marked Given, HashSet<long> Seen, bool Late, bool Recorded = false);
}
