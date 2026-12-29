using System.Collections.Frozen;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Custody;

/// <summary>
/// The chain read as a series of accesses, for the audit: the readings, the refusals, the reversals revealed, the grants with their revocations, the reports of personal data with
/// their decisions, the codes of a campaign looked up and the requests to export, opened, decided, produced and delivered, the newest first. The domain of each line comes from the function of the database that answers only the domain of an item, so nothing of the content is read. Reads only; adds no event.
/// </summary>
public sealed class AccessSeries
{
    private const int MostTaken = 101;
    private const int MostSkipped = 1_000_000;
    private const NpgsqlDbType TextArray = (NpgsqlDbType)((int)NpgsqlDbType.Array + (int)NpgsqlDbType.Text);

    private static readonly CustodyStep[] Refusals =
    [
        CustodyStep.AccessRefused, CustodyStep.ReversalRequestRefused, CustodyStep.ReversalAuthorizationRefused, CustodyStep.ReversalDenied, CustodyStep.ItemEmptyingRefused,
        CustodyStep.AssignmentRefused, CustodyStep.GlossaryExampleRefused
    ];

    private static readonly CustodyStep[] Accesses =
    [
        CustodyStep.RawTextRead, CustodyStep.SanitizedTextRead, CustodyStep.PseudonymizedTextRead, CustodyStep.OccurrencesRead, CustodyStep.OriginRead,
        CustodyStep.ReversalEntriesRead, CustodyStep.ReversalRequestRead, CustodyStep.ReversalRevealed, CustodyStep.DomainGranted, CustodyStep.DomainGrantRevoked,
        CustodyStep.ReportRecorded, CustodyStep.ReportConfirmed, CustodyStep.ReportRejected, CustodyStep.CampaignLabelRead, CustodyStep.ExportRequestRead,
        CustodyStep.ExportRequested, CustodyStep.ExportApproved, CustodyStep.ExportRefused, CustodyStep.ExportProduced, CustodyStep.ExportBlocked, CustodyStep.ExportReleased,
        CustodyStep.ExportDelivered,
        .. Refusals
    ];

    private static readonly FrozenDictionary<string, CustodyStep> Steps = Enum.GetValues<CustodyStep>().ToFrozenDictionary(CustodyNames.Of, StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, CustodyReason> Reasons = Enum.GetValues<CustodyReason>().ToFrozenDictionary(CustodyNames.Of, StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, CustodyItemKind> Kinds = Enum.GetValues<CustodyItemKind>().ToFrozenDictionary(CustodyNames.Of, StringComparer.Ordinal);

    private readonly NpgsqlDataSource dataSource;

    /// <summary>The series is read through the data source built with the application's credential.</summary>
    /// <param name="dataSource">The source of the connection.</param>
    public AccessSeries(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>A page of the events of access the filter keeps, the newest first.</summary>
    /// <param name="filter">The interval, the person, the domain, the refusals alone and the page.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public Task<IReadOnlyList<AccessEvent>> PageAsync(AccessFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentOutOfRangeException.ThrowIfNegative(filter.Skip);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(filter.Skip, MostSkipped);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(filter.Take);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(filter.Take, MostTaken);
        return ReadingAsync(filter, cancellationToken);
    }

    private async Task<IReadOnlyList<AccessEvent>> ReadingAsync(AccessFilter filter, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(AccessStatements.Page);
        await using (command.ConfigureAwait(false))
        {
            var steps = (filter.RefusalsOnly ? Refusals : Accesses).Select(CustodyNames.Of).ToArray();
            _ = command.Parameters.AddWithValue("steps", TextArray, steps);
            _ = command.Parameters.AddWithValue("start", NpgsqlDbType.TimestampTz, filter.Start.UtcDateTime);
            _ = command.Parameters.AddWithValue("end", NpgsqlDbType.TimestampTz, filter.End.UtcDateTime);
            _ = command.Parameters.AddWithValue("person", NpgsqlDbType.Text, (object?)filter.Person ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("domain", NpgsqlDbType.Text, (object?)filter.Domain ?? DBNull.Value);
            _ = command.Parameters.AddWithValue("take", NpgsqlDbType.Integer, filter.Take);
            _ = command.Parameters.AddWithValue("skip", NpgsqlDbType.Integer, filter.Skip);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                var events = new List<AccessEvent>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    events.Add(new AccessEvent(
                        reader.GetFieldValue<DateTimeOffset>(0),
                        TextOf(reader, 1),
                        TextOf(reader, 2),
                        Steps[reader.GetString(3)],
                        Reasons[reader.GetString(4)],
                        new CustodyItem(Kinds[reader.GetString(5)], reader.GetInt64(6)))
                    {
                        Route = TextOf(reader, 7),
                        Term = TextOf(reader, 8),
                        Grantee = TextOf(reader, 9),
                        ReportedItem = reader.IsDBNull(10) ? null : reader.GetInt64(10),
                        Label = TextOf(reader, 11),
                    });
                }

                return events;
            }
        }
    }

    private static string? TextOf(NpgsqlDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
}
