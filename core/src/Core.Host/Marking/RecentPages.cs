using System.Diagnostics.CodeAnalysis;

namespace Core.Host.Marking;

/// <summary>What each page said last of its sendings, kept for the pages that said something most lately, up to a limit: the one silent for longest is forgotten first.</summary>
/// <typeparam name="T">What a page says.</typeparam>
internal sealed class RecentPages<T>
{
    /// <summary>How many pages are kept, as many as the forms a person keeps open.</summary>
    internal const int Limit = 100;

    private readonly Dictionary<string, (T Said, long Turn)> of = [];

    private long turns;

    /// <summary>Keeps what the page says now, forgetting the page silent for longest when there are more than the limit.</summary>
    internal void Set(string page, T said)
    {
        of[page] = (said, ++turns);
        if (of.Count > Limit)
        {
            _ = of.Remove(of.MinBy(pair => pair.Value.Turn).Key);
        }
    }

    /// <summary>What the page said last, when it is kept.</summary>
    internal bool TryGetValue(string page, [MaybeNullWhen(false)] out T said)
    {
        var kept = of.TryGetValue(page, out var entry);
        said = entry.Said;
        return kept;
    }

    /// <summary>What every page kept said last, apart from what any of them says from now on.</summary>
    internal Dictionary<string, T> Copy() => of.ToDictionary(pair => pair.Key, pair => pair.Value.Said, StringComparer.Ordinal);
}
