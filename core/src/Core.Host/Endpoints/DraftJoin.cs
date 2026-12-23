using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Drafting;

namespace Core.Host.Endpoints;

/// <summary>What a page sent put over what stands of the draft of the person on the item, at the level it was sent at, which another page of them may have marked since: the sending in the background and the form
/// refused go the same way.</summary>
internal static class DraftJoin
{
    /// <summary>What the database has of the person on the item: what they recorded last, read before the draft, which a recording meanwhile takes with it.</summary>
    internal static async Task<Held> HeldAsync(MarkingSources sources, ServedForm target, CancellationToken cancellationToken)
    {
        if (sources.Drafts is not { } drafts || target.Item is not { } item)
        {
            return new(new(null, null), []);
        }

        var ofItem = await drafts.LastRecordedAsync(target.Domain, target.Reader, item, whole: false, cancellationToken);
        var ofMaterial = await drafts.LastRecordedAsync(target.Domain, target.Reader, item, whole: true, cancellationToken);
        return new(new(ofItem, ofMaterial), await drafts.OfAsync(target.Domain, target.Reader, item, cancellationToken));
    }

    /// <summary>Puts what a page sent over what stands of the draft, in its turn, and keeps what comes of it: the marks of another page the sending did not change stay. What ended with a
    /// recording is not brought back, and counts as kept.</summary>
    internal static async Task<Joined> JoinedAsync(MarkingSources sources, ServedForm target, Sending sending, CancellationToken cancellationToken)
    {
        var (place, items, given, sent) = sending;
        var read = items.Of(given.Whole);

        // Followed before the sending takes its place, since the recording may be in the database and not yet counted here; what the database does not answer is asked again by the next one.
        var asked = HeldAsync(sources, target, cancellationToken);
        await ((Task)asked).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (asked.IsCompletedSuccessfully)
        {
            var known = await asked;
            read.Order.Follow(known.Recordings, known.Of(given.Whole) is not null);
            if (known.Of(given.Whole) is { } found && sources.Marking?.InForce.Of(target.Domain) is { Taxonomy: var taxonomy })
            {
                read.Order.Resume(read, MarkingDraftEndpoint.Fitting(MarkingDraftEndpoint.MarkedOf(found), taxonomy));
            }
        }

        // A page that changes its level takes there the support of the blocks it does not show, and leaves the draft of the level it was at as it is.
        var (was, newest) = (read.Showed, place is null || !items.Orders.Arrivals.HasAfter(place));
        if (newest)
        {
            (read.Showed, items.Whole) = (items.ShowedAt(given.Whole), given.Whole);
        }

        var now = read.Showed;
        var earlier = read.Order.Last?.Read ?? read;
        var (unkept, support) = (earlier.Unkept, MarkingSupport.Carried(earlier.Support, was, now));
        var taken = read.Order.Take(place, read, given, sent.Seen);
        sent = sent with { Seen = taken.Seen };
        read.Showed = (taken.Late && read.Showed is { } later ? later : given) with { Support = MarkingSupport.Merged(read.Showed?.Support, sending.Cut, sent) };
        if (taken.Recorded || (taken is { Late: true, Seen.Count: 0 } && !unkept))
        {
            return new(taken.Given, DraftOutcome.Kept) { Drafts = asked.IsCompletedSuccessfully ? (await asked).Drafts : [] };
        }

        // Remembered before the database is waited for, which may not answer: the page counts this sending as delivered.
        sent = sent with { Before = MarkingSupport.PiecesOf(taken.Before) };
        (taken.Read.Unkept, taken.Read.Support) = (true, MarkingSupport.Merged(support, sending.Cut, sent));
        var held = await asked;
        var kept = MarkingSupport.Carried(held.Of(given.Whole) is { } draft ? draft.Support : sending.Undrafted, was, now);
        support = unkept ? taken.Read.Support : MarkingSupport.Merged(kept, sending.Cut, sent);
        var marked = taken.Given with { Support = support };
        return new(marked, await MarkingDraftEndpoint.KeepAsync(sources, target, taken.Read, marked, held.Recordings.Of(given.Whole), cancellationToken)) { Drafts = held.Drafts };
    }

    /// <summary>What the database has of the person on the item.</summary>
    /// <param name="Recordings">What they recorded last.</param>
    /// <param name="Drafts">Their drafts, one for each level at most.</param>
    internal sealed record Held(DraftOrder.Recordings Recordings, IReadOnlyList<AnnotationDraft> Drafts)
    {
        /// <summary>The draft of the level given; none when there is none.</summary>
        internal AnnotationDraft? Of(bool whole) => Drafts.FirstOrDefault(draft => draft.Whole == whole);
    }

    /// <summary>What a page sent to be put over what stands of the draft.</summary>
    /// <param name="Place">The place the page gave it; none for the form posted whole.</param>
    /// <param name="Read">What is kept under the opening it counts for.</param>
    /// <param name="Given">What it marks, the support aside.</param>
    /// <param name="Sent">What it says of the support.</param>
    internal sealed record Sending(DraftOrder.Place? Place, ReadItems Read, MarkingForm.Marked Given, MarkingSupport.Sent Sent)
    {
        /// <summary>What is kept under the opening the page was shown with, whose cut its pieces are of; none when it is not known.</summary>
        public ReadItems? Cut { get; init; }

        /// <summary>The support it goes over when the database keeps no draft; none when it goes over nothing.</summary>
        public string? Undrafted { get; init; }
    }

    /// <summary>What came of a sending.</summary>
    /// <param name="Given">What stands marked, the support with it.</param>
    /// <param name="Outcome">What became of the draft; none when there is nowhere to keep one.</param>
    internal sealed record Joined(MarkingForm.Marked Given, DraftOutcome? Outcome)
    {
        /// <summary>The drafts the database had before the sending, which leaves the one of the other level as it is; none when it did not answer.</summary>
        public IReadOnlyList<AnnotationDraft> Drafts { get; init; } = [];
    }
}
