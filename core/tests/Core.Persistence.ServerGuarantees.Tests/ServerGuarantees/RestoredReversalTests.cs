using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The shift of the dates and the reversal in the copy (issues 909 and 915): the copy carries the shift, the request, its authorization already expired and the revelation made while
/// it held, and the load puts them back as they were, though the authorization no longer holds and its events are not of the transaction of the load. Once the window closes, the
/// database refuses again what it refused before.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredReversalTests
{
    /// <summary>
    /// A third person who authorizes, the shift of the first domain, a request of the first person, its authorization that expired a day ago and the revelation made the day
    /// before, each with its event, in one transaction of the superuser, which no row policy holds and whose domain undeclared the guards of the reversal let by.
    /// </summary>
    private const string History =
        "INSERT INTO public.person (name, function_name) VALUES ('zqx-third', 'Anotação'); "
        + "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (1, 'person', 3, 'person_created', 'administrative_act'); "
        + "INSERT INTO content.date_shift (domain_id, shift, dek_epoch, dek_wrapped) VALUES (1, '\\x0102'::bytea, 1, '\\x0304'::bytea); "
        + "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'domain', 1, 'date_shift_drawn', 'administrative_act'); "
        + "WITH r AS (INSERT INTO content.reversal_request (domain_id, item_id, marker, requested_by, requested_at, term_days, justification, dek_epoch, dek_wrapped) "
        + "VALUES (1, 1, 'PESSOA_48291307', 1, now() - interval '3 days', 30, '\\x05'::bytea, 1, '\\x06'::bytea) RETURNING id) "
        + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT 1, false, 'reversal_request', r.id, 'reversal_requested', 'administrative_act', 'PESSOA_48291307' FROM r; "
        + "WITH a AS (INSERT INTO content.reversal_authorization (domain_id, request_id, authorized_by, authorized_at, valid_until) "
        + "SELECT 1, max(id), 3, now() - interval '2 days', now() - interval '1 day' FROM content.reversal_request RETURNING id, request_id) "
        + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT 3, false, 'reversal_authorization', a.id, 'reversal_authorized', 'administrative_act', a.request_id::text FROM a; "
        + "WITH v AS (INSERT INTO content.reversal_revelation (domain_id, authorization_id, revealed_at) "
        + "SELECT 1, max(id), now() - interval '36 hours' FROM content.reversal_authorization RETURNING id, authorization_id) "
        + "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "SELECT 1, false, 'reversal_revelation', v.id, 'reversal_revealed', 'administrative_act', v.authorization_id::text FROM v";

    /// <summary>A revelation by each authorization restored: with none restored, nothing is written and nothing is refused.</summary>
    private const string Revelation = "INSERT INTO content.reversal_revelation (domain_id, authorization_id) SELECT 1, id FROM content.reversal_authorization";

    private static readonly string[] Tables = ["content.date_shift", "content.reversal_request", "content.reversal_authorization", "content.reversal_revelation"];

    [DatabaseFact]
    public async Task CopyCarriesTheShiftTheRequestTheExpiredAuthorizationAndTheRevelationAsTheDatabaseHasThem()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: world => world.RunAsSuperuserAsync(History));

        var source = await RowsAsync(copied.World.DataSource);
        var files = await Task.WhenAll(Tables.Select(table => File.ReadAllLinesAsync(Path.Combine(copied.Folder, table + ".jsonl"), TestContext.Current.CancellationToken)));

        Assert.All(source, Assert.NotNull);
        Assert.Equal(source, files.Select(lines => string.Join('|', lines)));
    }

    [DatabaseFact]
    public async Task ShiftRequestExpiredAuthorizationAndRevelationComeBackAsTheCopyHasThem()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: world => world.RunAsSuperuserAsync(History));
        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = await RowsAsync(copied.World.DataSource);

        Assert.All(source, Assert.NotNull);
        Assert.Equal(source, await RowsAsync(restored.App));
    }

    [DatabaseFact]
    public async Task RestoredDatabaseRefusesARevelationByTheExpiredAuthorizationOnceTheWindowCloses()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: world => world.RunAsSuperuserAsync(History));
        await using var restored = await RestoredCopy.LoadAsync(copied);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => InDomainAsync(restored.App, Revelation));

        Assert.Equal(("CE007", "reversal_revelation_in_force"), (refused.SqlState, refused.ConstraintName));
    }

    private static async Task<string?[]> RowsAsync(NpgsqlDataSource app)
    {
        var rows = new List<string?>();
        foreach (var table in Tables)
        {
            // nosemgrep: sql-concatenation-csharp interpolates only the name of a table of this test, never a value.
            rows.Add((string?)await InDomainAsync(app, $"SELECT pg_catalog.string_agg(pg_catalog.to_jsonb(t)::text, '|' ORDER BY id) FROM {table} t"));
        }

        return [.. rows];
    }

    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of this test and the names of its tables, never input.")]
    private static async Task<object?> InDomainAsync(NpgsqlDataSource app, string statement)
    {
        await using var transaction = await ContentTransaction.BeginAsync(app, ContentActor.Of(SystemWork.GuaranteeCheck), 1, TestContext.Current.CancellationToken);
        await using var command = transaction.CreateCommand(statement);
        var result = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
        return result is DBNull ? null : result;
    }
}
