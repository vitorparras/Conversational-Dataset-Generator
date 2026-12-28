namespace Core.Persistence.Content.Exporting;

/// <summary>How many items leave and how many stay out, never by reason nor by category: compared before and after an item is emptied, those would give back what a person answered.</summary>
/// <param name="Items">How many items leave.</param>
/// <param name="LeftOut">How many stay out.</param>
/// <param name="Emptied">How many of the ones that stay out have no text anymore.</param>
public sealed record ExportTotals(int Items, long LeftOut, int Emptied)
{
    /// <summary>The totals of what was counted.</summary>
    /// <param name="counts">What was counted, with the reasons.</param>
    public static ExportTotals Of(ExportRequestCounts counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        return new ExportTotals(counts.Items, counts.LeftOut.Values.Sum(items => (long)items), counts.LeftOut.GetValueOrDefault("emptied"));
    }
}
