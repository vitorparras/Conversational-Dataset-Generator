using Core.Host.Screens;
using Core.Host.Submissions;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;

namespace Core.Host.Endpoints;

/// <summary>
/// What the screen of the batches (#608) reads for one page: the domains granted by their identifiers, the batches of those domains alone from the register of the submissions,
/// and the names of who submitted, read once for the page. Nothing of the material is read.
/// </summary>
internal static class BatchListing
{
    private const string Removed = "Pessoa removida";

    /// <summary>The last page the address may ask for: past it the register would skip more than it reads for each domain, so the page stops there and says there is no next.</summary>
    internal static int LastPage { get; } = BatchRegister.MostSkipped / BatchesScreen.Size;

    /// <summary>The rows of the page asked, whether any domain is granted, and whether a next page exists; one more batch than the page holds is read to know it.</summary>
    /// <param name="register">The register.</param>
    /// <param name="listing">The listing of the domains.</param>
    /// <param name="registry">The registry of the people.</param>
    /// <param name="granted">The names of the domains granted to the one who entered.</param>
    /// <param name="filter">The state, the period and the page, as the address asks for them, the page from one up to <see cref="LastPage"/>, and the submissions in course before the reading.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal static async Task<(List<BatchesScreen.Row> Rows, bool Granted, bool HasNext)> PageAsync(
        BatchRegister register,
        DomainListing listing,
        PersonRegistry registry,
        IEnumerable<string> granted,
        (ContentActor Actor, BatchState? State, DateTimeOffset? From, DateTimeOffset? Until, int Page, RunningSubmissions.Glance Submissions) filter,
        CancellationToken cancellationToken)
    {
        var rows = new List<BatchesScreen.Row>();
        var domains = await GrantedDomains.OfAsync(listing, granted, cancellationToken).ConfigureAwait(false);
        if (domains.Count == 0)
        {
            return (rows, false, false);
        }

        var asked = new BatchFilter
        {
            Actor = filter.Actor,
            Domains = domains.Keys,
            State = filter.State,
            From = filter.From,
            Until = filter.Until,
            Skip = (filter.Page - 1) * BatchesScreen.Size,
            Take = BatchesScreen.Size + 1,
        };
        var found = await register.ListAsync(asked, cancellationToken).ConfigureAwait(false);
        var names = await registry.NamesOfAsync(found.Select(entry => entry.SubmittedBy), cancellationToken).ConfigureAwait(false);
        rows.AddRange(found.Take(BatchesScreen.Size).Select(entry => RowOf(entry, domains[entry.DomainId], filter.Submissions.Of(entry), names)));
        return (rows, true, found.Count > BatchesScreen.Size && filter.Page < LastPage);
    }

    /// <summary>One batch as the list shows it: the domain and the person by name, a person the registry no longer has said as removed and never by the identifier.</summary>
    private static BatchesScreen.Row RowOf(BatchEntry entry, string domain, SubmissionStanding standing, IReadOnlyDictionary<long, string> names) => new(
        entry.Id,
        domain,
        entry.State,
        entry.Reason,
        names.TryGetValue(entry.SubmittedBy, out var name) ? name : Removed,
        entry.SubmittedAt,
        entry.Receipt is { } receipt ? new BatchesScreen.Receipt(receipt.Bytes, receipt.Digest, receipt.Warning, receipt.Declared) : null)
    {
        Standing = standing,
    };
}
