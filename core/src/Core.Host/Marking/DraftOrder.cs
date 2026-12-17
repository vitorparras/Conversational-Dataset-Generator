using Core.Host.Screens;

namespace Core.Host.Marking;

/// <summary>
/// The order the page gave to the sendings of its draft, which the network does not keep: what the last one marked stands, and a late one adds only the items no later one showed, since each
/// sending brings the boxes of the block the page had then. It is used in the turn of the draft, one sending at a time.
/// </summary>
internal sealed class DraftOrder
{
    private readonly Dictionary<long, long> shown = [];

    private (long Order, MarkingForm.Marked Given)? last;

    /// <summary>What stands once the sending arrived. One with no number is of a form posted whole, whose page another one takes the place of, and starts the order again.</summary>
    /// <param name="order">The number the page gave the sending; none when it gave none.</param>
    /// <param name="given">What the sending marked.</param>
    /// <param name="seen">The items whose pieces the sending shows.</param>
    internal Taken Take(long? order, MarkingForm.Marked given, HashSet<long> seen)
    {
        if (order is not { } number)
        {
            last = null;
            shown.Clear();
            return new(given, seen, Late: false);
        }

        HashSet<long> current = [.. seen.Where(item => !shown.TryGetValue(item, out var later) || later <= number)];
        foreach (var item in current)
        {
            shown[item] = number;
        }

        if (last is { } newer && newer.Order > number)
        {
            return new(newer.Given, current, Late: true);
        }

        last = (number, given);
        return new(given, current, Late: false);
    }

    /// <summary>What stands of the draft after a sending.</summary>
    /// <param name="Given">What the last sending of the page marked.</param>
    /// <param name="Seen">The items whose pieces stand as this sending brought them.</param>
    /// <param name="Late">Whether a later sending of the page had arrived before.</param>
    internal sealed record Taken(MarkingForm.Marked Given, HashSet<long> Seen, bool Late);
}
