namespace Core.Persistence.Content.Exporting;

/// <summary>A page of the requests to export of a domain, the newest first.</summary>
/// <param name="Requests">The requests of the page.</param>
/// <param name="Total">How many the domain has.</param>
public sealed record ExportPage(IReadOnlyList<ListedExport> Requests, int Total)
{
    /// <summary>How many a page shows.</summary>
    public const int Size = 20;
}
