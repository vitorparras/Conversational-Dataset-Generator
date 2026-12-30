using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Migrations;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// A database of its own on the shared server, made the way tools/database makes cdg: owned by the role owner, open to app alone,
/// with pgaudit installed and the public schema handed to owner. A migration test runs here, so that the registry it writes is
/// never seen by another test; the database is dropped on dispose. Connections are not pooled, so the drop finds none open.
/// </summary>
internal sealed class ScratchDatabase : IAsyncDisposable
{
    private static readonly Lock ModelGate = new();
    private static Task<string>? sharedModel;

    private readonly string superuserConnectionString;
    private readonly string name;

    private ScratchDatabase(string superuserConnectionString, string name, string ownerConnectionString, string appConnectionString)
    {
        this.superuserConnectionString = superuserConnectionString;
        this.name = name;
        OwnerConnectionString = ownerConnectionString;
        AppConnectionString = appConnectionString;
    }

    /// <summary>The connection string of the role that owns the database, pointing at the scratch database.</summary>
    public string OwnerConnectionString { get; }

    /// <summary>The connection string of the application role, pointing at the scratch database.</summary>
    public string AppConnectionString { get; }

    /// <summary>The connection string of the superuser, pointing at the scratch database, for a test that needs a session the owner and the application cannot have.</summary>
    public string SuperuserConnectionString => Unpooled(superuserConnectionString, name);

    /// <summary>The dump pg_dump writes for this database, run as the superuser.</summary>
    public async Task<string> DumpAsync() => await (await PostgresFixture.SharedAsync()).DumpAsync(name);

    public static Task<ScratchDatabase> CreateAsync() => CreateAsync(null);

    /// <summary>
    /// A database of its own with every embedded migration applied: a copy of the model this test process migrated once, with the same steps, the same schema and the same rows.
    /// The copy is the test's alone and is dropped on dispose like any other.
    /// </summary>
    public static async Task<ScratchDatabase> MigratedAsync() => await CreateAsync(await SharedModelAsync());

    /// <summary>
    /// A model of the caller's own, migrated now with the steps this process loads and closed to connections, since a copy refuses a model someone is connected to;
    /// dropped on dispose, and at once if the migration fails. For a test that must not lean on the model another test, or another mutant in the same process, made.
    /// </summary>
    public static async Task<ScratchDatabase> ModelAsync()
    {
        var model = await CreateAsync(null);
        try
        {
            var migrated = await model.MigrateAsync(EmbeddedMigrations.Load());
            if (migrated.Outcome != MigrationOutcome.Applied)
            {
                throw new InvalidOperationException($"The model was not migrated: {migrated.Outcome}, step {migrated.Step}, SQLSTATE {migrated.SqlState}.");
            }

            await ExecuteAsync(model.superuserConnectionString, $"ALTER DATABASE {model.name} WITH ALLOW_CONNECTIONS false");
            return model;
        }
        catch
        {
            await model.DisposeAsync();
            throw;
        }
    }

    /// <summary>A database of its own, copied from this model.</summary>
    public Task<ScratchDatabase> CopyAsync() => CreateAsync(name);

    /// <summary>A role that can connect and use the public schema and holds no grant on any table, dropped on dispose.</summary>
    public Task<ScratchRole> CreateBareRoleAsync() => ScratchRole.CreateAsync(superuserConnectionString, name);

    /// <summary>One run of the migration over these steps, as the role owner.</summary>
    public async Task<MigrationResult> MigrateAsync(IReadOnlyList<MigrationStep> steps)
    {
        await using var dataSource = NpgsqlDataSource.Create(OwnerConnectionString);
        return await new MigrationRunner(dataSource, steps).RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Runs the statements as the role owner, in one batch.</summary>
    public Task RunAsOwnerAsync(params string[] statements) => ExecuteAsync(OwnerConnectionString, statements);

    /// <summary>
    /// Runs the statement as the superuser, over this database: what neither the application nor the owner may do, for a test that arranges a defect.
    /// The superuser is not held to the row policy.
    /// </summary>
    [SuppressMessage("Security", "CA2100", Justification = "The calling test builds the statement by interpolating names read from the catalog of its own database, never input.")]
    public async Task ExecuteAsSuperuserAsync(string statement, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Sql.OpenAsync(Unpooled(superuserConnectionString, name));
        await using var command = new NpgsqlCommand(statement, connection);
        foreach (var (parameterName, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(parameterName, value);
        }

        _ = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>The labels recorded as used, in order, as the role owner.</summary>
    public Task<IReadOnlyList<string>> RecordedLabelsAsOwnerAsync() =>
        ReadFirstColumnAsync(new NpgsqlCommand("SELECT label FROM public.derivation_label ORDER BY label"));

    /// <summary>How the triggers of the label table are enabled (O origin, A always), as the role owner.</summary>
    public Task<IReadOnlyList<string>> TriggerModesAsOwnerAsync() =>
        ReadFirstColumnAsync(new NpgsqlCommand("SELECT tgenabled::text FROM pg_trigger WHERE tgrelid = 'public.derivation_label'::regclass AND NOT tgisinternal"));

    /// <summary>The first column of the rows the query returns, as the role owner, in the order the query gives.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The queries are literals of the calling tests, never input.")]
    public Task<IReadOnlyList<string>> FirstColumnAsOwnerAsync(string query) => ReadFirstColumnAsync(new NpgsqlCommand(query));

    /// <summary>Takes back the read the migration gave the role app on the registry, as the role owner.</summary>
    public Task RevokeRegistryReadAsync() =>
        ExecuteAsync(OwnerConnectionString, "REVOKE SELECT ON public.schema_version FROM app");

    /// <summary>Records the labels as already used, as the role owner, the only one that writes the table until the steps that encrypt grant it to another.</summary>
    public async Task RecordLabelsAsync(IEnumerable<string> labels)
    {
        await using var connection = await Sql.OpenAsync(OwnerConnectionString);
        await using var command = new NpgsqlCommand("INSERT INTO public.derivation_label (label) SELECT unnest(@labels)", connection);
        _ = command.Parameters.AddWithValue("labels", labels.ToArray());
        _ = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Waits for a session of this database that is running the statement and ends it from the server, as a restart or an operator would.
    /// The run in progress is what holds that session, so a run that ends first will never have one: that is a failure at once, not a minute of waiting.
    /// </summary>
    public async Task TerminateSessionRunningAsync(string statement, IAsyncResult running)
    {
        const string Terminate = "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @name AND state = 'active' AND query LIKE @statement AND pid <> pg_backend_pid()";
        await using var connection = await Sql.OpenAsync(superuserConnectionString);
        await using var command = new NpgsqlCommand(Terminate, connection);
        _ = command.Parameters.AddWithValue("name", name);
        _ = command.Parameters.AddWithValue("statement", $"%{statement}%");
        var deadline = DateTimeOffset.UtcNow.AddSeconds(60);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) is true)
            {
                return;
            }

            if (running.IsCompleted)
            {
                throw new InvalidOperationException($"The run ended before any session of {name} ran the statement.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }

        throw new TimeoutException($"No session of {name} ran the statement within a minute.");
    }

    /// <summary>Whether a table of that name exists in the public schema.</summary>
    public async Task<bool> TableExistsAsync(string table)
    {
        await using var connection = await Sql.OpenAsync(OwnerConnectionString);
        await using var command = new NpgsqlCommand("SELECT to_regclass(@name) IS NOT NULL", connection);
        _ = command.Parameters.AddWithValue("name", $"public.{table}");
        return (bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>The rows of the registry in order of version; the registry must exist.</summary>
    public async Task<IReadOnlyList<RegistryRow>> ReadRegistryAsync()
    {
        await using var connection = await Sql.OpenAsync(OwnerConnectionString);
        await using var command = new NpgsqlCommand("SELECT version, name, sha256, applied_at, applied_by FROM public.schema_version ORDER BY version", connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<RegistryRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            var appliedAt = await reader.GetFieldValueAsync<DateTimeOffset>(3, TestContext.Current.CancellationToken);
            rows.Add(new RegistryRow(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), appliedAt, reader.GetString(4)));
        }

        return rows;
    }

    /// <summary>The rows of the failure table in order of id; the table must exist.</summary>
    public async Task<IReadOnlyList<FailureRow>> ReadFailuresAsync()
    {
        await using var connection = await Sql.OpenAsync(OwnerConnectionString);
        await using var command = new NpgsqlCommand("SELECT version, name, sha256, sqlstate, failed_at, failed_by FROM public.schema_failure ORDER BY id", connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<FailureRow>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            var failedAt = await reader.GetFieldValueAsync<DateTimeOffset>(4, TestContext.Current.CancellationToken);
            var sqlState = await reader.IsDBNullAsync(3, TestContext.Current.CancellationToken) ? null : reader.GetString(3);
            rows.Add(new FailureRow(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), sqlState, failedAt, reader.GetString(5)));
        }

        return rows;
    }

    /// <summary>The column names of a table of the public schema, in order of position.</summary>
    public async Task<IReadOnlyList<string>> ColumnsOfAsync(string table)
    {
        await using var connection = await Sql.OpenAsync(OwnerConnectionString);
        await using var command = new NpgsqlCommand(
            "SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @table ORDER BY ordinal_position", connection);
        _ = command.Parameters.AddWithValue("table", table);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var columns = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    private async Task<IReadOnlyList<string>> ReadFirstColumnAsync(NpgsqlCommand command)
    {
        await using var connection = await Sql.OpenAsync(OwnerConnectionString);
        command.Connection = connection;
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var values = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            values.Add(reader.GetString(0));
        }

        await command.DisposeAsync();
        return values;
    }

    public async ValueTask DisposeAsync() => await DropAsync(superuserConnectionString, name);

    /// <summary>
    /// Drops the database, rolling back first the transactions prepared in it: a test that died before its disposal leaves one behind, and the drop refuses a database it holds,
    /// even forced.
    /// </summary>
    internal static async Task DropAsync(string superuserConnectionString, string database)
    {
        string[] prepared;
        await using (var connection = await Sql.OpenAsync(superuserConnectionString))
        await using (var command = new NpgsqlCommand("SELECT coalesce(array_agg(gid), '{}') FROM pg_catalog.pg_prepared_xacts WHERE database = @database", connection))
        {
            _ = command.Parameters.AddWithValue("database", database);
            prepared = (string[])(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        }

        // A prepared transaction is ended only from a session of its own database.
        foreach (var gid in prepared)
        {
            await ExecuteAsync(Unpooled(superuserConnectionString, database), $"ROLLBACK PREPARED '{gid.Replace("'", "''", StringComparison.Ordinal)}'");
        }

        await ExecuteAsync(superuserConnectionString, $"DROP DATABASE IF EXISTS {database} WITH (FORCE)");
    }

    private static async Task<ScratchDatabase> CreateAsync(string? model)
    {
        var shared = await PostgresFixture.SharedAsync();
        var name = $"zqx_mig_{Guid.NewGuid():N}";
        await ExecuteAsync(shared.SuperuserConnectionString, $"CREATE DATABASE {name} OWNER owner" + (model is null ? string.Empty : $" TEMPLATE {model}"));

        // The grants on the database itself are not part of what a copy takes from its model; what is inside it is.
        await ExecuteAsync(shared.SuperuserConnectionString, $"REVOKE ALL ON DATABASE {name} FROM PUBLIC");
        await ExecuteAsync(shared.SuperuserConnectionString, $"GRANT CONNECT ON DATABASE {name} TO app");
        if (model is null)
        {
            await ExecuteAsync(
                Unpooled(shared.SuperuserConnectionString, name),
                "CREATE EXTENSION pgaudit",
                "ALTER SCHEMA public OWNER TO owner",
                "REVOKE ALL ON SCHEMA public FROM PUBLIC",
                "GRANT USAGE ON SCHEMA public TO app");
        }

        return new ScratchDatabase(shared.SuperuserConnectionString, name, Unpooled(shared.OwnerConnectionString, name), Unpooled(shared.AppConnectionString, name));
    }

    /// <summary>
    /// The model of <see cref="MigratedAsync"/>, made once per process under a name of its own, so that a server reused from an earlier run never lends a model of older
    /// steps. Its name is that of a scratch database, so it goes with the container or, on a reused server, with the scratch databases the next run drops on start.
    /// </summary>
    private static Task<string> SharedModelAsync()
    {
        lock (ModelGate)
        {
            // A model that failed is made again, not lent: a test process can outlive the mutant it failed under.
            if (sharedModel is null || sharedModel.IsFaulted || sharedModel.IsCanceled)
            {
                sharedModel = MigrateModelAsync();
            }

            return sharedModel;
        }
    }

    private static async Task<string> MigrateModelAsync() => (await ModelAsync()).name;

    private static string Unpooled(string connectionString, string database) =>
        new NpgsqlConnectionStringBuilder(connectionString) { Database = database, Pooling = false }.ConnectionString;

    private static async Task ExecuteAsync(string connectionString, params string[] statements)
    {
        await using var connection = await Sql.OpenAsync(connectionString);
        await using var batch = new NpgsqlBatch(connection);
        foreach (var statement in statements)
        {
            batch.BatchCommands.Add(new NpgsqlBatchCommand(statement));
        }

        _ = await batch.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>One row of <c>public.schema_failure</c>, without its identity.</summary>
    internal sealed record FailureRow(int Version, string Name, string Sha256, string? SqlState, DateTimeOffset FailedAt, string FailedBy);

    /// <summary>One row of <c>public.schema_version</c>.</summary>
    internal sealed record RegistryRow(int Version, string Name, string Sha256, DateTimeOffset AppliedAt, string AppliedBy);
}
