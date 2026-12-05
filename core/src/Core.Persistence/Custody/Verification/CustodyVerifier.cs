using System.Buffers.Binary;
using System.Data;
using System.Data.Common;
using Core.Persistence.Custody.Chain;
using Npgsql;

namespace Core.Persistence.Custody.Verification;

/// <summary>
/// Verifies the whole chain of custody on demand: reads every event in one consistent, read-only view, recomputes each digest here with its own encoding and not through
/// the function the database writes them with, tells the first event that does not hold, and records the verdict as an event of the chain written by the system.
/// A seal this installation made that the chain does not hold fails the verification as a broken link does, unless a restoration recorded after the seal explains it.
/// While the last verdict recorded is a failure the chain accepts no event but a verification and the reading of content, and nothing here rebuilds a link.
/// </summary>
public sealed class CustodyVerifier
{
    private const int Tries = 5;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(200);

    private readonly NpgsqlDataSource dataSource;
    private readonly TimeProvider time;
    private readonly CustodyChain chain;

    /// <summary>The verifier reads and records through the data source built with the application's credential.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    /// <param name="time">Tells the moment of the view.</param>
    public CustodyVerifier(NpgsqlDataSource dataSource, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        ArgumentNullException.ThrowIfNull(time);
        this.dataSource = dataSource;
        this.time = time;
        chain = new CustodyChain(dataSource);
    }

    /// <summary>The installation the seals given are told to be of or not; with none, a seal is compared with the chain whatever it says of its origin.</summary>
    public SealIdentity? Identity { get; init; }

    /// <summary>Verifies the chain and records the verdict; a verdict the chain did not accept (another writer was first, say) is told in the answer, and the verification may be repeated.</summary>
    /// <param name="cancellationToken">Cancels the verification.</param>
    public Task<ChainVerification> VerifyAsync(CancellationToken cancellationToken) => VerifyAsync(null, cancellationToken);

    /// <summary>
    /// Verifies the chain as above and, when a seal is given, tells whether the chain has the event the seal counts with the digest the seal holds.
    /// The seal is what whoever checks brought from outside the control of the database; nothing here reads it back from where it lives.
    /// A seal that does not hold leaves the links as they were found and is told in <see cref="ChainVerification.Seal" />; when it is one of this installation, the verdict is a failure.
    /// </summary>
    /// <param name="seal">The seal to compare the chain with; null to verify the links alone.</param>
    /// <param name="cancellationToken">Cancels the verification.</param>
    public Task<ChainVerification> VerifyAsync(ChainSeal? seal, CancellationToken cancellationToken) => VerifyAsync(seal, requestedBy: null, cancellationToken);

    /// <summary>
    /// Verifies the chain as above for someone who asked: the event that records the verdict carries the id of whoever asked, so that the history of the verifications says who did.
    /// </summary>
    /// <param name="seal">The seal to compare the chain with; null to verify the links alone.</param>
    /// <param name="requestedBy">The id of whoever asked; null for a verification nobody asked for.</param>
    /// <param name="cancellationToken">Cancels the verification.</param>
    public async Task<ChainVerification> VerifyAsync(ChainSeal? seal, long? requestedBy, CancellationToken cancellationToken)
    {
        var witness = seal is null ? null : await WitnessOfAsync(seal, cancellationToken).ConfigureAwait(false);
        var judge = new ChainJudge { Witness = witness };
        var verifiedAt = await ReadAsync(judge, cancellationToken).ConfigureAwait(false);
        var comparison = witness?.Compare();
        var recorded = await RecordAsync(Verdict(judge, comparison, requestedBy), cancellationToken).ConfigureAwait(false);
        return new ChainVerification
        {
            Scope = VerificationScope.Installation,
            EventsRead = judge.Read,
            VerifiedAt = verifiedAt,
            FirstInconsistent = judge.First,
            Seal = comparison,
            Recorded = recorded,
        };
    }

    private static CustodyEvent Verdict(ChainJudge judge, SealComparison? seal, long? requestedBy) =>
        (judge.First, seal, requestedBy) switch
        {
            (null, { Fails: true } failing, _) => CustodyEvent.SealFailed(judge.Read, failing.Outcome, requestedBy),
            (_, _, { } asker) => CustodyEvent.Verification(judge.Read, judge.First?.Sequence, asker),
            _ => CustodyEvent.Verification(judge.Read, judge.First?.Sequence),
        };

    private async Task<SealWitness> WitnessOfAsync(ChainSeal seal, CancellationToken cancellationToken)
    {
        if (Identity is null)
        {
            return new SealWitness { Sealed = seal };
        }

        var refused = await Identity.RefusalOfAsync(seal, cancellationToken).ConfigureAwait(false);
        return new SealWitness { Sealed = seal, Refused = refused, OriginUnknown = seal.Installation is null, Own = refused is null && seal.Installation is not null };
    }

    /// <summary>
    /// The verdict is added to the chain; a writer that met another at the same link is told so and nothing was written, so the verdict is added again after a short pause, up to the tries
    /// given, instead of leaving the chain without it until the next verification, which is minutes away. The reading is not made again. The answer of the last try is the one returned.
    /// </summary>
    private async Task<CustodyResult> RecordAsync(CustodyEvent verdict, CancellationToken cancellationToken)
    {
        var tries = 0;
        CustodyResult recorded;
        while (true)
        {
            recorded = await chain.AppendAsync(verdict, cancellationToken).ConfigureAwait(false);
            if (recorded.Outcome != CustodyOutcome.Conflict || ++tries >= Tries)
            {
                return recorded;
            }

            await Task.Delay(Pause, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Whether every link of the chain holds, read in one consistent, read-only view and recorded nowhere: for whoever has no credential to write, such as the applier.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<bool> HoldsAsync(CancellationToken cancellationToken)
    {
        var judge = new ChainJudge();
        _ = await ReadAsync(judge, cancellationToken).ConfigureAwait(false);
        return judge.First is null;
    }

    private async Task<DateTimeOffset> ReadAsync(ChainJudge judge, CancellationToken cancellationToken)
    {
        var connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
            await using (transaction.ConfigureAwait(false))
            {
                await ReadOnlyAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
                var verifiedAt = time.GetUtcNow();
                await FeedAsync(judge, connection, transaction, cancellationToken).ConfigureAwait(false);
                return verifiedAt;
            }
        }
    }

    private static async Task ReadOnlyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        var command = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction);
        await using (command.ConfigureAwait(false))
        {
            _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task FeedAsync(ChainJudge judge, NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken cancellationToken)
    {
        var command = new NpgsqlCommand(CustodyStatements.ReadChain, connection, transaction);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                await JudgeRowsAsync(judge, reader, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task JudgeRowsAsync(ChainJudge judge, DbDataReader reader, CancellationToken cancellationToken)
    {
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var stored = new StoredEvent(
                (long)reader["sequence"],
                BinaryPrimitives.ReadInt64BigEndian((byte[])reader["occurred_at_send"]),
                Optional(reader["actor_person_id"]),
                (bool)reader["actor_system"],
                (string)reader["item_kind"],
                (long)reader["item_id"],
                (string)reader["step"],
                (string)reader["reason"],
                Optional(reader["corrects"]),
                (byte[])reader["previous_digest"],
                (byte[])reader["digest"],
                (string)reader["recorded_by"],
                reader["reference"] as string);
            judge.Accept(stored);
        }
    }

    private static long? Optional(object value) => value is long present ? present : null;
}
