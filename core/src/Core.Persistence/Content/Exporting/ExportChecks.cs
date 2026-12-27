using System.Globalization;
using Core.Ingestion.Contracts.Residue;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>
/// The requests to export still to be checked, which are the ones with no result: one whose check was interrupted is among them again. The result is written once, by the system.
/// </summary>
public static class ExportChecks
{
    /// <summary>How many findings the list shows; one more is kept, to say that there are others.</summary>
    public const int Shown = 20;

    private const NpgsqlDbType TextArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Text);

    private static readonly Dictionary<ExportCheckOutcome, string> Outcomes = new()
    {
        [ExportCheckOutcome.Clear] = "clear",
        [ExportCheckOutcome.Blocked] = "blocked",
        [ExportCheckOutcome.Changed] = "changed",
        [ExportCheckOutcome.Unread] = "unread"
    };

    private static readonly Dictionary<ResidueKind, string> Kinds = new()
    {
        [ResidueKind.Document] = "document",
        [ResidueKind.Contact] = "contact",
        [ResidueKind.MapName] = "map_name"
    };

    /// <summary>The oldest request of the domain with no result; none when every one has it.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="domainId">The domain.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static async Task<ExportToCheck?> OldestAsync(NpgsqlDataSource dataSource, int domainId, CancellationToken cancellationToken)
    {
        var transaction = await OpeningAsync(dataSource, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var found = await RowsAsync(
                transaction.AsCustodyScope(),
                ContentQueries.ReadExportRequestToCheck,
                [],
                row => new ExportToCheck(row.GetInt64(0), row.GetInt64(1), row.GetString(2), row.GetBoolean(3), row.GetString(4)),
                cancellationToken).ConfigureAwait(false);
            return found.SingleOrDefault();
        }
    }

    /// <summary>Writes the result of the check of a request that has none, with the first findings; one already written stays.</summary>
    /// <param name="dataSource">The source with the credential of the application.</param>
    /// <param name="domainId">The domain.</param>
    /// <param name="request">The request.</param>
    /// <param name="check">How the check ended.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public static async Task CloseAsync(NpgsqlDataSource dataSource, int domainId, long request, ExportCheck check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(check);
        var kept = check.Findings.Take(Shown + 1).ToList();
        Bound[] values =
        [
            new("id", NpgsqlDbType.Bigint, request),
            new("outcome", NpgsqlDbType.Text, Outcomes[check.Outcome]),
            new("codes", TextArray, kept.Select(finding => finding.Code).ToArray()),
            new("kinds", TextArray, kept.Select(finding => Kinds[finding.Kind]).ToArray())
        ];
        var transaction = await OpeningAsync(dataSource, domainId, cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            _ = await ScalarAsync(transaction.AsCustodyScope(), (ContentQueries.CloseExportRequestCheck, values), cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    internal static ExportCheckOutcome OutcomeOf(string word) => Outcomes.Single(known => known.Value == word).Key;

    /// <summary>The findings as they are kept: the number of the item, none when it was in no item, and the kind.</summary>
    internal static IReadOnlyList<ListedFinding> FindingsOf(string kept, long[] emptied) => [.. kept.Split(',').Select(one => one.Split(':')).Select(one => FindingOf(one[0], one[1], emptied))];

    private static ListedFinding FindingOf(string item, string kind, long[] emptied)
    {
        long? of = item.Length == 0 ? null : long.Parse(item, CultureInfo.InvariantCulture);
        var isEmptied = of is { } id && emptied.Contains(id);
        return new ListedFinding(isEmptied ? null : of, Kinds.Single(known => known.Value == kind).Key, isEmptied);
    }

    private static Task<ContentTransaction> OpeningAsync(NpgsqlDataSource dataSource, int domainId, CancellationToken cancellationToken) =>
        ContentTransaction.BeginAsync(dataSource, ContentActor.Of(SystemWork.Assignment), domainId, cancellationToken);
}
