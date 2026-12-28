namespace Core.Persistence.Content.Exporting;

/// <summary>A page of the requests to export of a domain.</summary>
/// <param name="Requests">The requests of the page.</param>
/// <param name="Total">How many there are in all the pages.</param>
public sealed record ExportPage(IReadOnlyList<AskedExport> Requests, int Total)
{
    /// <summary>How many a page shows.</summary>
    public const int Size = 20;
}
