using System.Data;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>Reads what is recorded of a campaign for the rule of what leaves, all of it at one moment and without opening any text.</summary>
public static class ExportReading
{
    /// <summary>What is recorded of the campaign; null when the domain has none with that number. Who asks has to be judged before.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="domainId">The domain of the campaign.</param>
    /// <param name="campaign">The campaign.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static async Task<ExportFacts?> ReadAsync(NpgsqlDataSource dataSource, int domainId, long campaign, CancellationToken cancellationToken)
    {
        var transaction = await ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Assignment), domainId, IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            return await InScopeAsync(transaction.AsCustodyScope(), campaign, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The same, in a transaction already open by the system, for who reads more at the same moment.</summary>
    internal static async Task<ExportFacts?> InScopeAsync(CustodyScope scope, long campaign, CancellationToken cancellationToken)
    {
        Bound[] of = [new("campaign", NpgsqlDbType.Bigint, campaign)];
        var found = await RowsAsync(
            scope,
            ContentQueries.ReadExportCampaign,
            of,
            row => new ExportFacts(row.GetString(0), row.GetString(1), row.GetInt32(2), row.GetInt32(3)) { Versions = [], Items = [] },
            cancellationToken).ConfigureAwait(false);
        return found is [var facts] ? await WholeAsync(scope, facts, campaign, of, cancellationToken).ConfigureAwait(false) : null;
    }

    private static async Task<ExportFacts> WholeAsync(CustodyScope scope, ExportFacts facts, long campaign, Bound[] of, CancellationToken cancellationToken)
    {
        var last = (await ReadinessOpinions.GivenAsync(scope, campaign, cancellationToken).ConfigureAwait(false)).LastOrDefault();
        var standing = (await ReadinessOpinions.ItemsAsync(scope, campaign, cancellationToken).ConfigureAwait(false)).ToDictionary(item => item.Id);
        return facts with
        {
            Opinion = last,
            OpinionIsCurrent = last is not null && last.SetDigest == await ReadinessOpinions.DigestAsync(scope, campaign, cancellationToken).ConfigureAwait(false),
            Versions = await RowsAsync(scope, ContentQueries.ReadExportVersions, of, VersionOf, cancellationToken).ConfigureAwait(false),
            Items = await RowsAsync(scope, ContentQueries.ReadExportItems, of, row => ItemOf(row, standing[row.GetInt64(0)]), cancellationToken).ConfigureAwait(false)
        };
    }

    private static ExportedVersion VersionOf(NpgsqlDataReader row)
    {
        var digests = LinesOf(row, 2).Select(line => line.Split('=')).ToDictionary(line => line[0], line => line[1], StringComparer.Ordinal);

        // A category inside another is kept with the one above it, and an annotation names it alone.
        var categories = LinesOf(row, 1).Select(entry => entry[(entry.LastIndexOf('/') + 1)..]);
        return new ExportedVersion(row.GetString(0), [.. categories.Select(category => KeyValuePair.Create(category, digests.GetValueOrDefault(category)))], LinesOf(row, 3)) { HasText = row.GetBoolean(4) };
    }

    private static ExportedItem ItemOf(NpgsqlDataReader row, StandingItem standing) => new(standing, row.GetString(1), row.GetString(2))
    {
        TextDigest = row.GetString(3),
        Held = row.GetBoolean(4),
        ReadingsDigest = row.GetString(5),
        Categories = LinesOf(row, 6),
        Labels = LinesOf(row, 7),
        ChosenReason = row.IsDBNull(8) ? null : row.GetString(8),
    };

    internal static string[] LinesOf(NpgsqlDataReader row, int column) =>
        row.IsDBNull(column) ? [] : [.. row.GetString(column).Split('\n', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal)];
}
