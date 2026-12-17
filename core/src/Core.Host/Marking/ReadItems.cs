using System.Collections.Concurrent;
using Core.Host.Screens;
using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>The items whose text the core opened for the person under one load of the form, which only the server adds to, and which the scope of the annotation comes from; and the pieces of each one it offered to be marked as support.</summary>
internal sealed class ReadItems
{
    private readonly ConcurrentDictionary<long, bool> items = new();

    private readonly ConcurrentDictionary<long, IReadOnlyList<AnnotationSupport>> cuts = new();

    private readonly LevelMarks ofItem = new();

    private readonly LevelMarks ofMaterial = new();

    private DraftOrders orders = new();

    internal ReadItems() => Orders = orders;

    /// <summary>The items read so far, each once.</summary>
    internal IReadOnlyCollection<long> Snapshot() => [.. items.Keys];

    /// <summary>The pieces of the block last opened to report personal data, the only ones a report takes; none when none was opened, or the opening was lost.</summary>
    internal IReadOnlyList<AnnotationSupport> Reportable { get; set; } = [];

    /// <summary>The items whose words were last listed, each with the clearance of the text they were cut from, the only ones a doubt takes; none when no list was opened, or the opening was lost.</summary>
    internal IReadOnlyDictionary<long, long?> Doubtable { get; set; } = new Dictionary<long, long?>();

    /// <summary>The block last opened, in the order and of the author it was asked in, which the addresses that show no text do not say; none when none was opened.</summary>
    internal (int Number, bool ByNewest, string? Author)? Block { get; set; }

    /// <summary>Whether the page is at the level of the whole material, as it was shown or sent last.</summary>
    internal bool Whole { get; set; }

    /// <summary>The sendings of the drafts of both levels, the same for every form the person has of the item.</summary>
    internal DraftOrders Orders
    {
        get => orders;
        set => (orders, ofItem.Order, ofMaterial.Order) = (value, value.OfItem, value.OfMaterial);
    }

    /// <summary>What the page marks at the level given.</summary>
    internal LevelMarks Of(bool whole) => whole ? ofMaterial : ofItem;

    /// <summary>The page shows what is given, at the level of it, and nothing of the other.</summary>
    internal void Shows(MarkingForm.Marked given)
    {
        (Whole, Of(given.Whole).Showed, Of(!given.Whole).Showed) = (given.Whole, given, MarkingForm.Marked.Nothing);
    }

    /// <summary>A form given back under this opening goes on from what its page had shown under the one before; of one not known, every mark is then of the page.</summary>
    internal void GoesOnFrom(ReadItems? before)
    {
        if (Of(Whole).Showed is not null)
        {
            return;
        }

        Whole = before?.Whole ?? false;
        ofItem.Showed = before?.ofItem.Showed ?? MarkingForm.Marked.Nothing;
        ofMaterial.Showed = before?.ofMaterial.Showed ?? MarkingForm.Marked.Nothing;
    }

    /// <summary>What the page showed before what it sends now at the level given: when it was at the other, the support of the blocks it does not show comes from there.</summary>
    internal MarkingForm.Marked? ShowedAt(bool whole) =>
        whole == Whole || Of(Whole).Showed is not { } left ? Of(whole).Showed : (Of(whole).Showed ?? MarkingForm.Marked.Nothing) with { Support = left.Support };

    /// <summary>The pieces of the item as it was last shown; none when none was offered.</summary>
    internal IReadOnlyList<AnnotationSupport> CutOf(long item) => cuts.GetValueOrDefault(item) ?? [];

    internal void Show(long item, IReadOnlyList<AnnotationSupport> pieces) => cuts[item] = pieces;

    internal void Add(IEnumerable<long> read)
    {
        foreach (var item in read)
        {
            items[item] = true;
        }
    }
}
