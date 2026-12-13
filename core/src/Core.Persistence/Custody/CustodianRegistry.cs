using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using Npgsql;
using NpgsqlTypes;

namespace Core.Persistence.Custody;

/// <summary>
/// The custodians: the owner credential declares who holds each guard, ending the previous holder without erasing it, with the event in the chain of custody in the same transaction,
/// and the application reads who holds each now. The event carries the guard and never the name; a refusal writes nothing and says why.
/// </summary>
public sealed class CustodianRegistry
{
    private const string Lock = "SELECT pg_advisory_xact_lock(hashtext('public.custodian'));";

    private const string Holdable = """
        EXISTS (SELECT 1 FROM public.person WHERE id = @person AND active) AND NOT EXISTS (SELECT 1 FROM public.custodian WHERE person_id = @person AND role <> @role AND ended_at IS NULL)
        """;

    // The previous holder ends in a statement of its own, so the new row never meets it in force in the unique indexes.
    private const string EndPrevious = Lock + "UPDATE public.custodian SET ended_at = now() WHERE role = @role AND ended_at IS NULL AND " + Holdable;

    private const string Declare = "WITH made AS (INSERT INTO public.custodian (role, person_id) SELECT @role, @person WHERE " + Holdable + " RETURNING id) "
        + "SELECT EXISTS (SELECT 1 FROM public.person WHERE id = @person AND active), (SELECT id FROM made)";

    private const string InForce = """
        SELECT c.role, p.name, c.since FROM public.custodian c JOIN public.person p ON p.id = c.person_id WHERE c.ended_at IS NULL ORDER BY c.role DESC
        """;

    private static readonly RetryPlan Retries = RetryPlan.Fixed(5, TimeSpan.FromMilliseconds(100));

    private readonly NpgsqlDataSource dataSource;

    /// <summary>The registry over the data source given: the owner's to declare, the application's to read.</summary>
    /// <param name="dataSource">The source of the connections.</param>
    public CustodianRegistry(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);
        this.dataSource = dataSource;
    }

    /// <summary>Declares the active person as the holder of the guard from now on.</summary>
    /// <param name="role">The guard.</param>
    /// <param name="personId">The number of the person in the registry.</param>
    /// <param name="cancellationToken">Cancels the writing.</param>
    public async Task<CustodianOutcome> DeclareAsync(CustodianRole role, long personId, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        var attempt = await ConflictRetry.RunAsync(
            () => OnceAsync(NameOf(role), personId, cancellationToken), made => made.Chain == CustodyOutcome.Conflict, Retries, cancellationToken).ConfigureAwait(false);
        return attempt.Outcome;
    }

    /// <summary>Who holds each guard now; a guard nobody holds is absent.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public async Task<IReadOnlyList<Custodian>> InForceAsync(CancellationToken cancellationToken)
    {
        var command = dataSource.CreateCommand(InForce);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                var holders = new List<Custodian>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var role = reader.GetString(0) == NameOf(CustodianRole.Key) ? CustodianRole.Key : CustodianRole.Database;
                    holders.Add(new Custodian(role, reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2)));
                }

                return holders;
            }
        }
    }

    private static string NameOf(CustodianRole role) => role == CustodianRole.Key ? "key" : "database";

    /// <summary>One transaction: the end of the previous holder, the new one and its event; the refusal of any leaves nothing written.</summary>
    private async Task<Attempt> OnceAsync(string role, long personId, CancellationToken cancellationToken)
    {
        var refusal = CustodianOutcome.Declared;
        var chain = await CustodyTransaction.AppendAfterAsync(
            dataSource,
            async scope =>
            {
                var command = scope.CreateCommand(EndPrevious);
                await using (command.ConfigureAwait(false))
                {
                    Bind(command, role, personId);
                    _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }

                var (outcome, custodianId) = await DeclaredAsync(scope, role, personId, cancellationToken).ConfigureAwait(false);
                refusal = outcome;
                return custodianId is { } id ? CustodyEvent.CustodianDeclared(id, role) : null;
            },
            cancellationToken).ConfigureAwait(false);
        if (chain is null)
        {
            return new Attempt(refusal, Chain: null);
        }

        return new Attempt(chain.Outcome == CustodyOutcome.Appended ? CustodianOutcome.Declared : CustodianOutcome.ChainRefused, chain.Outcome);
    }

    private static async Task<(CustodianOutcome Outcome, long? CustodianId)> DeclaredAsync(CustodyScope scope, string role, long personId, CancellationToken cancellationToken)
    {
        var command = scope.CreateCommand(Declare);
        await using (command.ConfigureAwait(false))
        {
            Bind(command, role, personId);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                _ = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                if (!await reader.IsDBNullAsync(1, cancellationToken).ConfigureAwait(false))
                {
                    return (CustodianOutcome.Declared, reader.GetInt64(1));
                }

                return (reader.GetBoolean(0) ? CustodianOutcome.HoldsTheOtherRole : CustodianOutcome.PersonUnknown, null);
            }
        }
    }

    private static void Bind(NpgsqlCommand command, string role, long personId)
    {
        PersonQueries.Add(command, "role", NpgsqlDbType.Text, role);
        PersonQueries.Add(command, "person", NpgsqlDbType.Bigint, personId);
    }

    /// <summary>How one attempt ended, and what the chain answered when the change reached it.</summary>
    private sealed record Attempt(CustodianOutcome Outcome, CustodyOutcome? Chain);
}
