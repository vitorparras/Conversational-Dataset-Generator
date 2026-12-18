using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Marking;

/// <summary>What each page said last of its sendings, kept for the pages that said something most lately, up to a limit: the one silent for longest is forgotten first.</summary>
/// <typeparam name="TKey">What names a page.</typeparam>
/// <typeparam name="T">What a page says.</typeparam>
internal sealed class RecentPages<TKey, T>
    where TKey : notnull
{
    /// <summary>How many pages are kept unless told otherwise, as many as the forms a person keeps open.</summary>
    internal const int Limit = 100;

    private readonly int limit;

    /// <summary>Keeps as many pages as the forms a person keeps open.</summary>
    internal RecentPages()
        : this(Limit)
    {
    }

    /// <summary>Keeps as many pages as the limit given.</summary>
    /// <param name="limit">How many pages are kept.</param>
    internal RecentPages(int limit) => this.limit = limit;

    private readonly Dictionary<TKey, (T Said, long Turn)> of = [];

    private long turns;

    /// <summary>Keeps what the page says now, forgetting the page silent for longest when there are more than the limit.</summary>
    internal void Set(TKey page, T said)
    {
        of[page] = (said, ++turns);
        if (of.Count > limit)
        {
            _ = of.Remove(of.MinBy(pair => pair.Value.Turn).Key);
        }
    }

    /// <summary>What the page said last, when it is kept.</summary>
    internal bool TryGetValue(TKey page, [MaybeNullWhen(false)] out T said)
    {
        var kept = of.TryGetValue(page, out var entry);
        said = entry.Said;
        return kept;
    }

    /// <summary>What every page kept said last, apart from what any of them says from now on.</summary>
    internal Dictionary<TKey, T> Copy() => of.ToDictionary(pair => pair.Key, pair => pair.Value.Said);

    /// <summary>Forgets every page.</summary>
    internal void Clear() => of.Clear();
}
