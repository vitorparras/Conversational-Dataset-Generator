using System.Collections.Concurrent;
using Core.Host.Screens;
using Core.Persistence.Content;

namespace Core.Host.Marking;

/// <summary>The items whose text the core opened for the person under one load of the form, which only the server adds to, and which the scope of the annotation comes from; and the pieces of each one it offered to be marked as support.</summary>
internal sealed class ReadItems
{
    private readonly ConcurrentDictionary<long, bool> items = new();

    private readonly ConcurrentDictionary<long, IReadOnlyList<AnnotationSupport>> cuts = new();

    private (MarkingForm.Marked? Marks, int Ends) showed;

    /// <summary>The items read so far, each once.</summary>
    internal IReadOnlyCollection<long> Snapshot() => [.. items.Keys];

    /// <summary>The pieces of the block last opened to report personal data, the only ones a report takes; none when none was opened, or the opening was lost.</summary>
    internal IReadOnlyList<AnnotationSupport> Reportable { get; set; } = [];

    /// <summary>The items whose words were last listed, each with the clearance of the text they were cut from, the only ones a doubt takes; none when no list was opened, or the opening was lost.</summary>
    internal IReadOnlyDictionary<long, long?> Doubtable { get; set; } = new Dictionary<long, long?>();

    /// <summary>The block last opened, in the order and of the author it was asked in, which the addresses that show no text do not say; none when none was opened.</summary>
    internal (int Number, bool ByNewest, string? Author)? Block { get; set; }

    /// <summary>Whether the last sending of the draft was not kept, or is on its way; <see cref="Support"/> then stands in the place of the one of the draft.</summary>
    internal bool Unkept { get; set; }

    /// <summary>The support as it was last sent, or as the draft had it when the form was opened; none when there was none.</summary>
    internal string? Support { get; set; }

    /// <summary>What the page of the opening shows as marked, or sent last, which tells what it changes next; none until it is shown. Of a draft that ended since, nothing: what the page
    /// still marks is then all its own, and goes whole into the next draft.</summary>
    internal MarkingForm.Marked? Showed
    {
        get => showed.Marks is null || showed.Ends == Order.Ends ? showed.Marks : MarkingForm.Marked.Nothing;
        set => showed = (value, Order.Ends);
    }

    /// <summary>The order of the sendings of the draft, the same for every form the person has of the item.</summary>
    internal DraftOrder Order { get; set; } = new();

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
