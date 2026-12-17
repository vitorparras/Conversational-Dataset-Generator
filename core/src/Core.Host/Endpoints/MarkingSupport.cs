using System.Globalization;
using Core.Annotation;
using Core.Boundary.Text;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;

namespace Core.Host.Endpoints;

/// <summary>
/// The support marked over the text: the pieces the server cuts of each item it shows, and what stays marked when the page sends the pieces of one block. The page sends only the names
/// of the pieces, and the limits are always the ones of the cut kept under the opening.
/// </summary>
internal static class MarkingSupport
{
    /// <summary>The most pieces one annotation takes as its support.</summary>
    internal const int Most = 200;

    /// <summary>The items of the block shown whose pieces can be marked, each with the clearance of its text before it is opened, none when it has no text to read: every item when the
    /// material can be annotated as a whole, the item of the form alone when it cannot, and none in a form annotated by span.</summary>
    internal static Task<IReadOnlyDictionary<long, long?>> OfferedAsync(MarkingSources sources, ServedForm target, MaterialText.View view, CancellationToken cancellationToken) =>
        ClearancesAsync(sources, target, SpanRule.Admits(view.Form) ? [] : ShownIn(view).Where(item => target.Material is not null || item == target.Item), cancellationToken);

    /// <summary>The items of the block shown that have a text to read.</summary>
    internal static IEnumerable<long> ShownIn(MaterialText.View view) => MaterialBlocks.In(view.Parts, view.Block).Where(part => !part.Emptied).Select(part => part.ItemId);

    /// <summary>The clearance of the text of each item, read before the text is opened.</summary>
    internal static async Task<IReadOnlyDictionary<long, long?>> ClearancesAsync(MarkingSources sources, ServedForm target, IEnumerable<long> items, CancellationToken cancellationToken)
    {
        if (sources.Store is not { } store)
        {
            return new Dictionary<long, long?>();
        }

        var asked = items.ToHashSet();
        var read = await store.ClearancesOfAsync(target.Reader, target.Domain, asked, cancellationToken);
        return asked.ToDictionary(item => item, item => read.TryGetValue(item, out var clearance) ? clearance : (long?)null);
    }

    /// <summary>The whole text and the sentences of it, under the clearance it was read with; none for an item with no text to read.</summary>
    internal static IReadOnlyList<AnnotationSupport> CutOf(long item, long? clearance, ContentReadResult? opened) =>
        clearance is { } current && opened?.Text is { } text
            ? [.. SupportUnits.Of(text, new TextBoundaries()).Select(unit => new AnnotationSupport(item, unit.Number, unit.Start, unit.End, current))]
            : [];

    /// <summary>Keeps the cut of each item offered under the opening of the form: the last one shown is the one its marks are read against, and its boxes show the marks of the draft now.</summary>
    internal static void Show(MarkingForm.View form, IReadOnlyDictionary<long, long?> offered, IReadOnlyDictionary<long, ContentReadResult> opened)
    {
        foreach (var (item, clearance) in offered)
        {
            form.Read.Show(item, CutOf(item, clearance, opened.GetValueOrDefault(item)));
        }

        var marked = form.Read.Of(form.Read.Whole);
        if (marked.Showed is { } showed)
        {
            var marks = AnnotationSupport.Of(showed.Support).Where(mark => !offered.ContainsKey(mark.ItemId)).Concat(AnnotationSupport.Of(form.Given.Support).Where(mark => offered.ContainsKey(mark.ItemId)));
            marked.Showed = showed with { Support = AnnotationSupport.LinesOf(marks.OrderBy(mark => mark.ItemId).ThenBy(mark => mark.Unit)) };
        }
    }

    /// <summary>What was read under the opening the form names; none when the opening is not known.</summary>
    internal static ReadItems? ReadOf(MarkingSources sources, ServedForm target, IFormCollection form) =>
        sources.Opened?.Of(form[MarkingForm.OpeningField].ToString(), target) is { } opened ? sources.Marking?.Forms.Of(opened.Load, target)?.Read : null;

    /// <summary>What the form sent of the support, judged by nothing.</summary>
    internal static Sent SentOf(IFormCollection form)
    {
        var seen = form[SupportList.SeenField].Select(sent => long.TryParse(sent, NumberStyles.None, CultureInfo.InvariantCulture, out var shown) ? shown : 0);
        return new([.. seen], [.. form[SupportList.Field].OfType<string>()], form[SupportList.RemoveField]);
    }

    /// <summary>The marks kept with those sent: of an item the page shows, the pieces of its cut that came marked, or only the ones it changed when what it showed before is known; of any
    /// other, as they were. A mark whose text changed since is in no cut, so it stays until it is removed or its piece is marked again; with the cut lost in a restart, what was kept and is
    /// still marked stays.</summary>
    internal static string? Merged(string? kept, ReadItems? read, Sent sent)
    {
        var marks = AnnotationSupport.Of(kept);
        var cuts = sent.Seen.ToDictionary(item => item, item => read?.CutOf(item) ?? []);
        var fresh = cuts.Values.SelectMany(cut => cut).Where(Stands);
        var stays = marks.Where(mark => !cuts.TryGetValue(mark.ItemId, out var cut) || (cut.Count > 0 ? !cut.Contains(mark) : Stands(mark)));
        var standing = fresh.Concat(stays).DistinctBy(SupportList.NameOf).Where(mark => SupportList.NameOf(mark) != sent.Removed);
        return AnnotationSupport.LinesOf(standing.OrderBy(mark => mark.ItemId).ThenBy(mark => mark.Unit));

        bool Stands(AnnotationSupport piece)
        {
            var marked = sent.Marked.Contains(SupportList.NameOf(piece));
            return sent.Before is { } before && before.Contains(piece) == marked ? marks.Contains(piece) : marked;
        }
    }

    /// <summary>The support kept at a level with what its page marked at the other since, which the page takes along when it changes its level.</summary>
    /// <param name="kept">What is kept at the level.</param>
    /// <param name="before">What the page showed at the level when it left it.</param>
    /// <param name="now">What the page shows as it comes back to it.</param>
    internal static string? Carried(string? kept, MarkingForm.Marked? before, MarkingForm.Marked? now)
    {
        if (before?.Support == now?.Support)
        {
            return kept;
        }

        var (left, here) = (AnnotationSupport.Of(before?.Support), AnnotationSupport.Of(now?.Support));
        var marks = here.Except(left).Concat(AnnotationSupport.Of(kept).Except(left.Except(here))).DistinctBy(SupportList.NameOf);
        return AnnotationSupport.LinesOf(marks.OrderBy(mark => mark.ItemId).ThenBy(mark => mark.Unit));
    }

    /// <summary>The pieces of what a page showed as marked; none when what it showed is not known.</summary>
    internal static IReadOnlyList<AnnotationSupport>? PiecesOf(MarkingForm.Marked? showed) => showed is null ? null : AnnotationSupport.Of(showed.Support);

    /// <summary>Whether the two lists name the same pieces, whatever the text each was marked over.</summary>
    internal static bool SamePieces(string? one, string? other) =>
        AnnotationSupport.Of(one).Select(SupportList.NameOf).ToHashSet().SetEquals(AnnotationSupport.Of(other).Select(SupportList.NameOf));

    /// <summary>The form with the marks whose text changed since they were kept told apart, as the recording would refuse them.</summary>
    internal static async Task<MarkingForm.View> CheckedAsync(MarkingSources sources, ServedForm target, MarkingForm.View form, CancellationToken cancellationToken)
    {
        var marks = AnnotationSupport.Of(form.Given.Support);
        if (sources.Store is null || marks.Count == 0)
        {
            return form;
        }

        var current = await ClearancesAsync(sources, target, marks.Select(mark => mark.ItemId), cancellationToken);
        return form with { Unresolved = [.. marks.Where(mark => mark.Clearance != current[mark.ItemId])] };
    }

    /// <summary>What the form sent of the support.</summary>
    /// <param name="Seen">The items whose pieces the page shows.</param>
    /// <param name="Marked">The names of the pieces that came marked.</param>
    /// <param name="Removed">The name of the piece removed from the list; none when none was.</param>
    internal sealed record Sent(HashSet<long> Seen, HashSet<string> Marked, string? Removed)
    {
        /// <summary>The pieces the page showed as marked before, so that only what it changed counts; none when it is not known, and the boxes count as they came.</summary>
        public IReadOnlyList<AnnotationSupport>? Before { get; init; }
    }
}
