using System.Globalization;
using Core.Boundary.Text;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Reading;

namespace Core.Host.Endpoints;

/// <summary>What a post of the screen of annotation asks to see of the material.</summary>
internal static class MarkingAsked
{
    private const int LongestSearch = 200;

    /// <summary>What the post asks, kept only when it holds: a block past the last, an author the material does not hold or a blank search is as if not asked. The address asks nothing.</summary>
    // Only the button of the search opens more than a block; the term a block posts only marks the findings of that block. The search starts from the block open only when it cannot open every item,
    // and in another order or of another author that block is the first one with an item of it, or the one of the item annotated when none has.
    internal static MaterialText.View ViewOf(long id, MaterialOutline outline, IFormCollection? form)
    {
        string Asked(string key) => form?[key].ToString() ?? string.Empty;
        var authors = MaterialBlocks.AuthorsOf(outline.Parts);
        var author = authors.FirstOrDefault(marker => string.Equals(marker, Asked(MaterialText.AuthorKey), StringComparison.Ordinal));
        var newestFirst = string.Equals(Asked(MaterialText.OrderKey), MaterialText.NewestFirst, StringComparison.Ordinal);
        var parts = MaterialBlocks.Ordered(outline.Parts, newestFirst, author);
        var open = form?[MaterialText.OpenKey].OfType<string>().ToHashSet(StringComparer.Ordinal) ?? [];
        var numbered = int.TryParse(Asked(MaterialText.BlockKey), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var asked = open.Count == 0 ? numbered : MaterialBlocks.FirstOf(parts, open) ?? 0;
        var search = TextOpening.Of(Asked(MaterialText.SearchKey).Trim(), LongestSearch);
        var term = search.Length == 0 ? null : search;
        var pressed = string.Equals(Asked(MaterialText.ActKey), MaterialText.SearchAct, StringComparison.Ordinal);
        var keeps = !pressed || (term is not null && MaterialBlocks.IsPastOneSearch(parts));
        var block = keeps && asked >= 1 && asked <= MaterialBlocks.CountOf(parts.Count) ? asked : MaterialBlocks.BlockOf(parts, id);
        return new MaterialText.View(id, outline.Parts.FirstOrDefault(part => part.ItemId == id)?.Form, parts, block)
        {
            BatchId = outline.BatchId,
            Total = outline.Parts.Count,
            Authors = authors,
            Author = author,
            ByNewest = newestFirst,
            Search = term,
            Searched = term is not null && pressed,
        };
    }

    /// <summary>The material at the block last opened beside the form; as it was when none was.</summary>
    internal static MaterialText.View AtLastBlock(MaterialText.View view, ReadItems? read)
    {
        if (read?.Block is not { } block)
        {
            return view;
        }

        return view with { Parts = MaterialBlocks.Ordered(view.Parts, block.ByNewest, block.Author), Block = block.Number, ByNewest = block.ByNewest, Author = block.Author };
    }
}
