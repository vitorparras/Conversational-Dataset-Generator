using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>
/// The order each page gave to its sendings of the draft of one level, which the network does not keep, and what stands of the draft once they arrive: each sending puts over what stands only what its page
/// changed since it was shown, so that a page opened before the marks of another does not take them away, and a late one adds only the items nothing after it showed in its own page. Every
/// opening of the person on the item shares it, so that a late sending finds what a page opened meanwhile marked. It is used in the turn of the draft, one sending at a time.
/// </summary>
internal sealed class DraftOrder
{
    /// <summary>How many items the sendings remember what showed them, as many as the pages kept show at once, a block each.</summary>
    internal const int ShownLimit = RecentPages<string, long>.Limit * MaterialBlocks.Size;

    private const int LongestPage = 64;

    private readonly RecentPages<string, long> lastOf = new();

    private readonly RecentPages<(LevelMarks Read, long Item), Place?> shown = new(ShownLimit);

    private readonly RecentPages<string, (long Number, Recordings At)> awaited = new();

    private Dictionary<string, long> recordedOf = [];

    private Recordings? recorded;

    /// <summary>What stands of the draft; none when nothing was sent since it last ended.</summary>
    internal Standing? Last { get; private set; }

    /// <summary>How many drafts ended so far, which tells a page shown with one of them from the pages of the one that stands.</summary>
    internal int Ends { get; private set; }

    /// <summary>The place the sending says it has; none when it says none, or one that is not understood.</summary>
    internal static Place? PlaceOf(string? sent)
    {
        var parts = sent?.Split(':') ?? [];
        return parts is [{ Length: > 0 and <= LongestPage } page, var number] && long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? new(page, value) : null;
    }

    /// <summary>What stands of the draft under the recordings given; none when one of them took it, or when the database keeps it no more.</summary>
    /// <param name="now">What the person recorded last.</param>
    /// <param name="drafted">Whether the database keeps a draft of the person on the item, at the level.</param>
    internal Standing? StandingAt(Recordings now, bool drafted) => Last is { } last && (drafted || last.Read.Unkept) && !last.EndedBy(now) ? last : null;

    /// <summary>Ends the draft when a recording took it, read from the database, since a sending may arrive before the server counts the recording: what each page had sent until then is of no
    /// draft any more.</summary>
    internal void Follow(Recordings now, bool drafted)
    {
        recorded = now;
        if (StandingAt(now, drafted) is { } standing)
        {
            Last = standing with { After = standing.After ?? now };
        }
        else
        {
            End();
        }
    }

    /// <summary>Ends the draft at once, as the person recorded at its level: what each page had sent until then is of no draft any more.</summary>
    internal void End()
    {
        if (Last is null)
        {
            return;
        }

        (Last, recordedOf) = (null, lastOf.Copy());
        shown.Clear();
        Ends++;
    }

    /// <summary>The draft the database keeps stands when no sending of it is remembered, as after a restart, so that the next one is joined to it.</summary>
    internal void Resume(LevelMarks read, MarkingForm.Marked draft) => Last ??= new(read, draft, recorded);

    /// <summary>The page was loaded again without the sending of the place given, which is of the draft that stood then, and of none after a recording.</summary>
    internal void Await(Place place, Recordings now)
    {
        if (!awaited.TryGetValue(place.Page, out var before) || before.Number < place.Number)
        {
            awaited.Set(place.Page, (place.Number, now));
        }
    }

    /// <summary>What stands once the sending arrived.</summary>
    /// <param name="place">The place the page gave the sending; none when it gave none, as the form posted whole, which comes after all that arrived.</param>
    /// <param name="read">What is marked at the level under the opening the sending came from, with what its page showed before it.</param>
    /// <param name="given">What the sending marked.</param>
    /// <param name="seen">The items whose pieces the sending shows.</param>
    internal Taken Take(Place? place, LevelMarks read, MarkingForm.Marked given, HashSet<long> seen)
    {
        if (place is not null && IsRecorded(place, given))
        {
            return new(read, given, [], Late: true) { Recorded = true };
        }

        var late = place is not null && Last is not null && lastOf.TryGetValue(place.Page, out var later) && later > place.Number;
        // An item forgotten beyond the limit counts as never shown, and the late sending brings it back.
        HashSet<long> current = late ? [.. seen.Where(item => !shown.TryGetValue((read, item), out var by) || (by is not null && by.Page == place!.Page && by.Number < place.Number))] : seen;
        foreach (var item in current)
        {
            shown.Set((read, item), place);
        }

        var before = Last is null ? null : read.Showed;
        if (late)
        {
            return new(Last!.Read, Last.Given, current, Late: true) { Before = before };
        }

        if (place is not null)
        {
            lastOf.Set(place.Page, place.Number);
        }

        Last = new(read, before is null ? given : MarkingJoin.Of(before, given, Last!.Given), recorded);
        return new(read, Last.Given, current, Late: false) { Before = before };
    }

    private bool IsRecorded(Place place, MarkingForm.Marked given) =>
        (recordedOf.TryGetValue(place.Page, out var closed) && closed >= place.Number)
        || (awaited.TryGetValue(place.Page, out var waited) && waited.Number >= place.Number && recorded is { } now && now.End(waited.At, given.Whole));

    /// <summary>Where a sending stands among those of its page.</summary>
    /// <param name="Page">What names the page, each time it is loaded a new one.</param>
    /// <param name="Number">The number of the sending in the page, later ones greater.</param>
    internal sealed record Place(string Page, long Number);

    /// <summary>What the person recorded last of what a form marks, as the database has it.</summary>
    /// <param name="OfItem">The last annotation of the item; none when there is none.</param>
    /// <param name="OfMaterial">The last annotation of the whole material of it; none when there is none.</param>
    internal sealed record Recordings(long? OfItem, long? OfMaterial)
    {
        /// <summary>The recording a draft of the level given is kept after.</summary>
        internal long? Of(bool whole) => whole ? OfMaterial : OfItem;

        /// <summary>Whether a draft of the level given, sent after the recordings given, ended since: each ends with a recording of its level alone.</summary>
        internal bool End(Recordings after, bool whole) => Of(whole) != after.Of(whole);
    }

    /// <summary>What stands of the draft.</summary>
    /// <param name="Read">What is marked at the level under the opening of the last sending.</param>
    /// <param name="Given">What is marked, the support aside.</param>
    /// <param name="After">What the person had recorded when it was sent; none when it could not be read.</param>
    internal sealed record Standing(LevelMarks Read, MarkingForm.Marked Given, Recordings? After)
    {
        /// <summary>Whether one of the recordings given took it.</summary>
        internal bool EndedBy(Recordings now) => After is { } after && now.End(after, Given.Whole);
    }

    /// <summary>What stands of the draft after a sending.</summary>
    /// <param name="Read">What is marked at the level under the opening of the last sending.</param>
    /// <param name="Given">What is marked, the support aside.</param>
    /// <param name="Seen">The items whose pieces the sending brings.</param>
    /// <param name="Late">Whether the page had made this sending, or a later one, before what stands.</param>
    internal sealed record Taken(LevelMarks Read, MarkingForm.Marked Given, HashSet<long> Seen, bool Late)
    {
        /// <summary>What the page of the sending showed as marked before it, when it was joined to what stood; none when the sending stands by itself.</summary>
        public MarkingForm.Marked? Before { get; init; }

        /// <summary>Whether the annotation was recorded since, so that this sending is of no draft.</summary>
        public bool Recorded { get; init; }
    }
}
