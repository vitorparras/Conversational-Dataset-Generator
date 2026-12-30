using System.Text.Json;
using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Content.Exporting;

/// <summary>A request to export as it stands: what was asked for and what was decided, with nothing that is sealed.</summary>
public sealed record AskedExport
{
    /// <summary>The request.</summary>
    public required long Id { get; init; }

    /// <summary>The campaign whose set is asked for.</summary>
    public required long Campaign { get; init; }

    /// <summary>The condition of use asked for.</summary>
    public required string Condition { get; init; }

    /// <summary>Whether what is restricted stays out.</summary>
    public required bool LeavesOut { get; init; }

    /// <summary>The digest of the set the request is of.</summary>
    public required string Digest { get; init; }

    /// <summary>What was counted when it was asked for, never by reason nor by category.</summary>
    public required ExportTotals Totals { get; init; }

    /// <summary>Who asked.</summary>
    public required long RequestedBy { get; init; }

    /// <summary>When it was asked for.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>How its check ended; none while it is still to be checked.</summary>
    public ExportCheckOutcome? Check { get; init; }

    /// <summary>What the check found that stops the production: one more than <see cref="ExportChecks.Shown"/> says that there are others.</summary>
    public IReadOnlyList<ListedFinding> Findings { get; init; } = [];

    /// <summary>Where it stands.</summary>
    public required ExportRequestStanding Standing { get; init; }

    /// <summary>Why it was refused, only when it was.</summary>
    public ExportRefusalReason? Reason { get; init; }

    /// <summary>Until when the approval holds or held, only when it was approved.</summary>
    public DateTimeOffset? ValidUntil { get; init; }

    /// <summary>The production that was delivered, or the last one; none before the first. The requests to decide on come without it.</summary>
    public ExportRunStanding? Run { get; init; }

    /// <summary>The delivery of its file; none while nobody took it. The requests to decide on come without it.</summary>
    public ExportHandover? Handover { get; init; }

    /// <summary>What the chain keeps of it, in its order. Only the history reads it.</summary>
    public IReadOnlyList<ExportEvent> Acts { get; init; } = [];

    /// <summary>Whether the set of the digest given can leave: the request was approved, the approval has not run out, and it was given to this set.</summary>
    /// <param name="digest">The digest of the set as it is now.</param>
    public bool HoldsFor(string digest) => Standing == ExportRequestStanding.Approved && string.Equals(Digest, digest, StringComparison.Ordinal);

    /// <summary>The name the database keeps for the reason; it accepts no other.</summary>
    internal static string NameOf(ExportRefusalReason reason) => reason switch
    {
        ExportRefusalReason.WrongSet => "wrong_set",
        ExportRefusalReason.WrongRecipient => "wrong_recipient",
        ExportRefusalReason.WrongCondition => "wrong_condition",
        ExportRefusalReason.Other => "other",
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    /// <summary>The request in the domain the scope declared; none when it holds no such request or who reads does not curate it.</summary>
    internal static async Task<AskedExport?> ReadAsync(CustodyScope scope, long requestId, CancellationToken cancellationToken) =>
        await RowsAsync(scope, ContentQueries.ReadExportRequest, [new("id", NpgsqlDbType.Bigint, requestId)], Of, cancellationToken).ConfigureAwait(false) is [var asked] ? asked : null;

    /// <summary>The same request, with its production and its delivery.</summary>
    internal static async Task<AskedExport?> ReadWithDeliveryAsync(CustodyScope scope, long requestId, CancellationToken cancellationToken) =>
        await ReadAsync(scope, requestId, cancellationToken).ConfigureAwait(false) is { } asked
        && await RowsAsync(scope, ContentQueries.ReadExportProductionAndDelivery, [new("id", NpgsqlDbType.Bigint, requestId)], row => asked.With(row, 0), cancellationToken).ConfigureAwait(false) is [var whole]
            ? whole
            : null;

    internal static AskedExport Of(NpgsqlDataReader row)
    {
        ExportRefusalReason? reason = row.IsDBNull(8) ? null : Enum.GetValues<ExportRefusalReason>().Single(value => NameOf(value) == row.GetString(8));
        return new AskedExport
        {
            Id = row.GetInt64(0),
            Campaign = row.GetInt64(1),
            Condition = row.GetString(2),
            LeavesOut = row.GetBoolean(3),
            Digest = row.GetString(4),
            Totals = ExportTotals.Of(JsonSerializer.Deserialize<ExportRequestCounts>(row.GetString(5), JsonSerializerOptions.Web)!),
            RequestedBy = row.GetInt64(6),
            RequestedAt = row.GetFieldValue<DateTimeOffset>(7),
            Check = row.IsDBNull(12) ? null : ExportChecks.OutcomeOf(row.GetString(12)),
            Findings = row.IsDBNull(13) ? [] : ExportChecks.FindingsOf(row.GetString(13), row.GetFieldValue<long[]>(14)),
            Standing = (row.GetBoolean(11), reason, row.GetBoolean(10)) switch
            {
                (false, _, _) => ExportRequestStanding.Waiting,
                (_, not null, _) => ExportRequestStanding.Refused,
                (_, _, var holds) => holds ? ExportRequestStanding.Approved : ExportRequestStanding.Expired,
            },
            Reason = reason,
            ValidUntil = row.IsDBNull(9) ? null : row.GetFieldValue<DateTimeOffset>(9),
        };
    }

    /// <summary>The request of a row that brings its production and its delivery too.</summary>
    internal static AskedExport WithDeliveryOf(NpgsqlDataReader row) => Of(row).With(row, 15);

    private AskedExport With(NpgsqlDataReader row, int first) => this with
    {
        Run = ExportRunStanding.Of(row, first),
        Handover = row.IsDBNull(first + 5) ? null : new ExportHandover(row.GetString(first + 5), row.GetFieldValue<DateTimeOffset>(first + 6), row.GetString(first + 7))
    };
}
