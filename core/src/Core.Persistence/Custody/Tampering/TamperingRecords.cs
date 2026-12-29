using Core.Persistence.Custody.Chain;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Custody.Tampering;

/// <summary>
/// The break of the chain recorded as tampering, which keeps every domain from exporting, and the decision by which each one exports again. Both live in the chain alone. The database says who
/// may write each, and this asks it before writing.
/// </summary>
public sealed class TamperingRecords
{
    private const string Pending = "SELECT sequence, document, recorded_at FROM public.undecided_tampering(@domain) ORDER BY sequence DESC LIMIT 1";
    private const string Refusal = "SELECT public.tampering_refusal(@step, @domain, @person)";

    private const string Waiting = "SELECT EXISTS (SELECT 1 FROM public.domain d, public.undecided_tampering(d.id) u WHERE u.document = @document)";

    private readonly NpgsqlDataSource dataSource;
    private readonly RetryPlan plan;

    /// <summary>The records over the database.</summary>
    /// <param name="dataSource">The source of the connections, with the application's credential.</param>
    /// <param name="time">The clock on which a write that conflicted pauses before it runs again.</param>
    public TamperingRecords(NpgsqlDataSource dataSource, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        plan = RetryPlan.OfTheChain(time);
    }

    /// <summary>The last tampering the domain has not decided on; none when nothing keeps it from exporting.</summary>
    /// <param name="domainId">The domain.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<PendingTampering?> PendingAsync(int domainId, CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(Pending);
        await using (command.ConfigureAwait(false))
        {
            _ = command.Parameters.AddWithValue("domain", domainId);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Read(reader) : null;
            }
        }
    }

    /// <summary>Records that a break of the chain was tampering; from then on no domain exports until it decides to.</summary>
    /// <param name="personId">Who records it, of the technical administration.</param>
    /// <param name="document">The document that concluded it, by its protocol.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<TamperingOutcome> RecordAsync(long personId, string? document, CancellationToken cancellationToken) =>
        WriteAsync(personId, domainId: null, seen: null, document, cancellationToken);

    /// <summary>Records the decision that the domain exports again after the tampering the person read.</summary>
    /// <param name="domainId">The domain, which the person curates.</param>
    /// <param name="personId">Who decides, other than who recorded any tampering that waits.</param>
    /// <param name="seen">The event of the last tampering the person read.</param>
    /// <param name="document">The document of the decision, by its protocol.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public Task<TamperingOutcome> DecideAsync(int domainId, long personId, long seen, string? document, CancellationToken cancellationToken) =>
        WriteAsync(personId, domainId, seen, document, cancellationToken);

    private async Task<TamperingOutcome> WriteAsync(long personId, int? domainId, long? seen, string? document, CancellationToken cancellationToken)
    {
        if (document is null || !ProtocolReference.IsValid(document))
        {
            return TamperingOutcome.NotADocument;
        }

        var written = domainId is { } domain ? CustodyEvent.TamperingDecided(personId, domain, document) : CustodyEvent.TamperingRecorded(personId, document);
        var refusal = TamperingOutcome.NotRecorded;
        var recorded = await ConflictRetry.RunAsync(
            () => CustodyTransaction.AppendAfterAsync(
                dataSource,
                async scope =>
                {
                    refusal = await RefusalAsync(scope, written, domainId, seen, cancellationToken).ConfigureAwait(false);
                    return refusal == TamperingOutcome.Recorded ? written : null;
                },
                cancellationToken),
            result => result?.Outcome == CustodyOutcome.Conflict,
            plan,
            cancellationToken).ConfigureAwait(false);
        return recorded switch
        {
            null => refusal,
            { Outcome: CustodyOutcome.Appended } => TamperingOutcome.Recorded,
            _ => TamperingOutcome.NotRecorded,
        };
    }

    private static async Task<TamperingOutcome> RefusalAsync(CustodyScope scope, CustodyEvent written, int? domainId, long? seen, CancellationToken cancellationToken)
    {
        Bound domain = new("domain", NpgsqlDbType.Integer, domainId);
        Bound[] values = [new("step", NpgsqlDbType.Text, CustodyNames.Of(written.Step)), domain, new("person", NpgsqlDbType.Bigint, written.Author.PersonId)];
        return await ScalarAsync(scope, (Refusal, values), cancellationToken).ConfigureAwait(false) switch
        {
            "tampering_function" => TamperingOutcome.WithoutFunction,
            "tampering_pending" => TamperingOutcome.NothingPending,
            "tampering_by_another" => TamperingOutcome.SamePerson,
            _ when seen is not null && (await RowsAsync(scope, Pending, [domain], Read, cancellationToken).ConfigureAwait(false)).Single().Sequence != seen => TamperingOutcome.Newer,
            _ when seen is null && await ScalarAsync(scope, (Waiting, [new("document", NpgsqlDbType.Text, written.Reference)]), cancellationToken).ConfigureAwait(false) is true =>
                TamperingOutcome.AlreadyRecorded,
            _ => TamperingOutcome.Recorded,
        };
    }

    private static PendingTampering Read(NpgsqlDataReader row) => new(row.GetInt64(0), row.GetString(1), row.GetFieldValue<DateTimeOffset>(2));
}
