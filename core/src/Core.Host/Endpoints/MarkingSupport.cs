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
    /// <summary>The items of the block shown whose pieces can be marked, each with the clearance of its text before it is opened, none when it has no text to read: every item when the
    /// material can be annotated as a whole, the item of the form alone when it cannot, and none in a form annotated by span.</summary>
    internal static async Task<IReadOnlyDictionary<long, long?>> OfferedAsync(MarkingSources sources, ServedForm target, MaterialText.View view, CancellationToken cancellationToken)
    {
        var offered = new Dictionary<long, long?>();
        if (sources.Store is not { } store || SpanRule.Admits(view.Form))
        {
            return offered;
        }

        var shown = MaterialBlocks.In(view.Parts, view.Block).Where(part => !part.Emptied).Select(part => part.ItemId);
        foreach (var item in shown.Where(item => target.Material is not null || item == target.Item))
        {
            offered[item] = await store.ClearanceOfAsync(target.Reader, target.Domain, item, cancellationToken);
        }

        return offered;
    }

    /// <summary>Keeps the cut of each item offered under the opening of the form: the last one shown is the one its marks are read against.</summary>
    internal static void Show(ReadItems read, IReadOnlyDictionary<long, long?> offered, IReadOnlyDictionary<long, ContentReadResult> opened)
    {
        var boundaries = new TextBoundaries();
        foreach (var (item, clearance) in offered)
        {
            read.Show(item, clearance is { } current && opened.GetValueOrDefault(item)?.Text is { } text
                ? [.. SupportUnits.Of(text, boundaries).Select(unit => new AnnotationSupport(item, unit.Number, unit.Start, unit.End, current))]
                : []);
        }
    }

    /// <summary>The support as it stands with what the form sent: the marks kept in the draft, with those of the block the page shows put as they came.</summary>
    internal static async Task<string?> SentAsync(MarkingSources sources, ServedForm target, IFormCollection form, CancellationToken cancellationToken)
    {
        var draft = sources.Drafts is { } drafts && target.Item is { } item ? await drafts.OfAsync(target.Domain, target.Reader, item, cancellationToken) : null;
        var read = sources.Opened?.Of(form[MarkingForm.OpeningField].ToString(), target) is { } opened ? sources.Marking?.Forms.Of(opened.Load, target)?.Read : null;
        var seen = form[SupportList.SeenField].Select(sent => long.TryParse(sent, NumberStyles.None, CultureInfo.InvariantCulture, out var shown) ? shown : 0);
        return Merged(draft?.Support, read, new([.. seen], [.. form[SupportList.Field].OfType<string>()], form[SupportList.RemoveField]));
    }

    /// <summary>The marks kept with those sent: of an item the page shows, the pieces of its cut that came marked; of any other, as they were. A mark whose text changed since is in no
    /// cut, so it stays until it is removed or its piece is marked again; with the cut lost in a restart, what was kept and is still marked stays.</summary>
    internal static string? Merged(string? kept, ReadItems? read, Sent sent)
    {
        bool IsMarked(AnnotationSupport piece) => sent.Marked.Contains(SupportList.NameOf(piece));
        var cuts = sent.Seen.ToDictionary(item => item, item => read?.CutOf(item) ?? []);
        var fresh = cuts.Values.SelectMany(cut => cut).Where(IsMarked);
        var stays = AnnotationSupport.Of(kept).Where(mark => !cuts.TryGetValue(mark.ItemId, out var cut) || (cut.Count > 0 ? !cut.Contains(mark) : IsMarked(mark)));
        var standing = fresh.Concat(stays).DistinctBy(SupportList.NameOf).Where(mark => SupportList.NameOf(mark) != sent.Removed);
        return AnnotationSupport.LinesOf(standing.OrderBy(mark => mark.ItemId).ThenBy(mark => mark.Unit));
    }

    /// <summary>The form with the marks whose text changed since they were kept told apart, as the recording would refuse them.</summary>
    internal static async Task<MarkingForm.View> CheckedAsync(MarkingSources sources, ServedForm target, MarkingForm.View form, CancellationToken cancellationToken)
    {
        if (sources.Store is not { } store)
        {
            return form;
        }

        // shortcut: one reading of the clearance for each item marked, a single one for all of them when a support of many items makes the page slow.
        var unresolved = new List<AnnotationSupport>();
        foreach (var marks in AnnotationSupport.Of(form.Given.Support).GroupBy(mark => mark.ItemId))
        {
            var current = await store.ClearanceOfAsync(target.Reader, target.Domain, marks.Key, cancellationToken);
            unresolved.AddRange(marks.Where(mark => mark.Clearance != current));
        }

        return form with { Unresolved = unresolved };
    }

    /// <summary>What the form sent of the support.</summary>
    /// <param name="Seen">The items whose pieces the page shows.</param>
    /// <param name="Marked">The names of the pieces that came marked.</param>
    /// <param name="Removed">The name of the piece removed from the list; none when none was.</param>
    internal sealed record Sent(HashSet<long> Seen, HashSet<string> Marked, string? Removed);
}
