using Core.Persistence.Content.Campaigning;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>Reads, for who curates the domain, the campaign that can be asked for and the requests already made, without opening anything sealed.</summary>
public static class ExportListing
{
    /// <summary>The campaign of the domain that closed last; null when none closed.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="domainId">The domain.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static Task<ClosedCampaign?> LastClosedAsync(NpgsqlDataSource dataSource, int domainId, CancellationToken cancellationToken) =>
        ClosedAsync(dataSource, domainId, campaign: null, cancellationToken);

    /// <summary>The campaign of the domain given, or the one that closed last; null when it is not closed.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="domainId">The domain.</param>
    /// <param name="campaign">The campaign; none for the last.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static async Task<ClosedCampaign?> ClosedAsync(NpgsqlDataSource dataSource, int domainId, long? campaign, CancellationToken cancellationToken)
    {
        var found = await InDomainAsync(
            dataSource,
            ContentActor.Of(SystemWork.Assignment),
            domainId,
            scope => RowsAsync(
                scope,
                ContentQueries.ReadLastClosedCampaign,
                [new("id", NpgsqlDbType.Bigint, campaign)],
                row => new ClosedCampaign(row.GetInt64(0), row.GetInt32(1), row.GetString(2), row.GetFieldValue<DateTimeOffset>(3), row.GetBoolean(4)),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        return found is [var last] ? last : null;
    }

    /// <summary>A page of the requests of the domain; none to who does not curate it.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="act">Who reads, and in which domain.</param>
    /// <param name="filter">Which of them to keep.</param>
    /// <param name="page">The page, from one.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static async Task<ExportPage> RequestsAsync(NpgsqlDataSource dataSource, CampaignAct act, ExportFilter filter, int page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        Bound[] kept =
        [
            new("start", NpgsqlDbType.TimestampTz, filter.Start?.UtcDateTime), new("end", NpgsqlDbType.TimestampTz, filter.End?.UtcDateTime),
            new("request", NpgsqlDbType.Bigint, filter.Request), new("mark", NpgsqlDbType.Text, filter.Mark), new("standing", NpgsqlDbType.Text, filter.IsDelivered ? "Delivered" : filter.Standing?.ToString())
        ];
        return await PageAsync(
            dataSource,
            act,
            (ContentQueries.ReadExportRequests, [.. kept, new("size", NpgsqlDbType.Integer, ExportPage.Size), new("skip", NpgsqlDbType.Bigint, (page - 1L) * ExportPage.Size)]),
            (ContentQueries.ReadExportRequestTotal, kept),
            AskedExport.WithDeliveryOf,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The oldest requests of the domain that wait for the decision of the person, never one they made; none to who does not curate it.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="act">Who reads, and in which domain.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static Task<ExportPage> ToDecideAsync(NpgsqlDataSource dataSource, CampaignAct act, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var person = new Bound("person", NpgsqlDbType.Bigint, act.PersonId);
        return PageAsync(
            dataSource,
            act,
            (ContentQueries.ReadExportRequestsToDecide, [person, new("size", NpgsqlDbType.Integer, ExportPage.Size)]),
            (ContentQueries.ReadExportRequestsToDecideTotal, [person]),
            AskedExport.Of,
            cancellationToken);
    }

    /// <summary>The request as it stands now; none when the domain holds no such request or who reads does not curate it.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="actor">Who reads: a person, or the system when it produces.</param>
    /// <param name="domainId">The domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static Task<AskedExport?> RequestAsync(NpgsqlDataSource dataSource, ContentActor actor, int domainId, long requestId, CancellationToken cancellationToken) =>
        InDomainAsync(dataSource, actor, domainId, scope => AskedExport.ReadWithDeliveryAsync(scope, requestId, cancellationToken), cancellationToken);

    /// <summary>The request with its production, its delivery and what the chain keeps of it; none when the domain holds no such request or who reads does not curate it.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="act">Who reads, and in which domain.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static async Task<AskedExport?> HistoryAsync(NpgsqlDataSource dataSource, CampaignAct act, long requestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        var found = await RequestsAsync(dataSource, act, new ExportFilter { Request = requestId }, page: 1, cancellationToken).ConfigureAwait(false);
        return found.Requests is [var request] ? request with { Acts = await InDomainAsync(dataSource, ContentActor.Person(act.PersonId), act.DomainId, ActsAsync, cancellationToken).ConfigureAwait(false) } : null;

        Task<List<ExportEvent>> ActsAsync(CustodyScope scope) => RowsAsync(scope, ContentQueries.ReadExportEvents, [new("id", NpgsqlDbType.Bigint, requestId)], EventOf, cancellationToken);
    }

    private static ExportEvent EventOf(NpgsqlDataReader row) => new(
        Enum.GetValues<CustodyStep>().Single(step => CustodyNames.Of(step) == row.GetString(0)), row.IsDBNull(1) ? null : row.GetString(1), row.GetFieldValue<DateTimeOffset>(2));

    private static Task<ExportPage> PageAsync(
        NpgsqlDataSource dataSource, CampaignAct act, (string Text, Bound[] Values) requests, (string Text, Bound[] Values) total, Func<NpgsqlDataReader, AskedExport> read,
        CancellationToken cancellationToken) => InDomainAsync(
            dataSource,
            ContentActor.Person(act.PersonId),
            act.DomainId,
            async scope => new ExportPage(
                await RowsAsync(scope, requests.Text, requests.Values, read, cancellationToken).ConfigureAwait(false),
                (int)(await ScalarAsync(scope, total, cancellationToken).ConfigureAwait(false) as long? ?? 0)),
            cancellationToken);

    /// <summary>What is read in the domain in the name of the actor, in a transaction of its own.</summary>
    internal static async Task<T> InDomainAsync<T>(NpgsqlDataSource dataSource, ContentActor actor, int domainId, Func<CustodyScope, Task<T>> read, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await read(transaction.AsCustodyScope()).ConfigureAwait(false);
        }
    }
}
