namespace Core.Agreement;

/// <summary>Which rows of a table are hidden, when what the rows of a column add up to is known or can be worked out.</summary>
internal static class HiddenRows
{
    /// <summary>The rows that give something away and the ones already hidden, and then the smallest of the others until what is hidden adds up, in every column, to a sum that gives nothing away.</summary>
    public static HashSet<string> Of(IEnumerable<KeyValuePair<string, IReadOnlyList<TrackedCount>>> rows, params IEnumerable<string> already)
    {
        List<KeyValuePair<string, IReadOnlyList<TrackedCount>>> all = [.. rows];
        HashSet<string> named = [.. already];
        var hidden = all.FindAll(row => named.Contains(row.Key) || row.Value.Any(count => count.GivesAway));
        var others = all.Except(hidden).Where(row => row.Value.Any(count => count.Now > 0)).OrderBy(row => row.Value.Sum(count => count.Now)).ThenBy(row => row.Key, StringComparer.Ordinal);
        foreach (var next in others.ToList())
        {
            if (!GivesAway(hidden))
            {
                break;
            }

            hidden.Add(next);
        }

        return [.. hidden.Select(row => row.Key)];
    }

    /// <summary>The same, for a table of one column.</summary>
    public static HashSet<string> Of(IEnumerable<KeyValuePair<string, TrackedCount>> rows) =>
        Of(rows.Select(row => new KeyValuePair<string, IReadOnlyList<TrackedCount>>(row.Key, [row.Value])));

    private static bool GivesAway(List<KeyValuePair<string, IReadOnlyList<TrackedCount>>> hidden) =>
        hidden.Count > 0 && Enumerable.Range(0, hidden[0].Value.Count).Any(column => TrackedCount.Sum([.. hidden.Select(row => row.Value[column])]).GivesAway);
}
