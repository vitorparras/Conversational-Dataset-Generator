using Core.Persistence.Content.Campaigning;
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
    public static async Task<ClosedCampaign?> LastClosedAsync(NpgsqlDataSource dataSource, int domainId, CancellationToken cancellationToken)
    {
        var found = await InDomainAsync(
            dataSource,
            ContentActor.Of(SystemWork.Assignment),
            domainId,
            scope => RowsAsync(
                scope,
                ContentQueries.ReadLastClosedCampaign,
                [],
                row => new ClosedCampaign(row.GetInt64(0), row.GetInt32(1), row.GetString(2), row.GetFieldValue<DateTimeOffset>(3), row.GetBoolean(4)),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
        return found is [var last] ? last : null;
    }

    /// <summary>A page of the requests of the domain; none to who does not curate it.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="act">Who reads, and in which domain.</param>
    /// <param name="page">The page, from one.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static async Task<ExportPage> RequestsAsync(NpgsqlDataSource dataSource, CampaignAct act, int page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(act);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        Bound[] cut = [new("size", NpgsqlDbType.Integer, ExportPage.Size), new("skip", NpgsqlDbType.Bigint, (page - 1L) * ExportPage.Size)];
        return await InDomainAsync(
            dataSource,
            ContentActor.Person(act.PersonId),
            act.DomainId,
            async scope => new ExportPage(
                await RowsAsync(
                    scope,
                    ContentQueries.ReadExportRequests,
                    cut,
                    ListedOf,
                    cancellationToken).ConfigureAwait(false),
                (int)(await ScalarAsync(scope, (ContentQueries.ReadExportRequestTotal, []), cancellationToken).ConfigureAwait(false) as long? ?? 0)),
            cancellationToken).ConfigureAwait(false);
    }

    private static ListedExport ListedOf(NpgsqlDataReader row) => new(row.GetInt64(0), row.GetInt32(1), row.GetFieldValue<DateTimeOffset>(2))
    {
        Check = row.IsDBNull(3) ? null : ExportChecks.OutcomeOf(row.GetString(3)),
        Findings = row.IsDBNull(4) ? [] : ExportChecks.FindingsOf(row.GetString(4), row.GetFieldValue<long[]>(5)),
    };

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
