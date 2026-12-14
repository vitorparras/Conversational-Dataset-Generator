using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The database gives a transaction its domain only for the actor declared with it: an active person while holding a grant in force in that domain, a work of the system
/// by its name. Any other actor sees no row, under the owner credential too, and so does a transaction that declares no actor.
/// </summary>
[Trait("Category", "Database")]
public sealed class ActorDeclarationTests
{
    /// <summary>The domains of the batches seen, one batch for each domain of the world, read with no filter.</summary>
    private const string Seen = "SELECT coalesce(string_agg(domain_id::text, ',' ORDER BY id), '') FROM content.ingestion_batch";

    // What the connection carries back to the pool: its process, the actor, the domain, the scope of the system and the batches it sees.
    private const string LeftOnTheConnection =
        "SELECT pg_backend_pid() || '|' || coalesce(current_setting('app.actor', true), '') || '|' || coalesce(current_setting('app.domain', true), '') || '|' "
        + "|| coalesce(current_setting('app.content_scope', true), '') || '|' || (" + Seen + ")";
    /// <summary>The items of the batch 1 that a function of the owner reads under the domain of the session, counted.</summary>
    private const string ItemsOfTheBatch = "SELECT count(*)::text FROM public.batch_item_ids(1, 1)";
    private const string GrantsInForce = "SELECT count(*) FROM public.domain_grant WHERE person_id = @person AND domain_id = @domain AND revoked_at IS NULL AND expires_at > now()";
    private const string Revoke = "UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = @person AND domain_id = @domain";

    private const string Expired = "INSERT INTO public.domain_grant (person_id, domain_id, granted_at, expires_at, purpose, term_reference, function_name) "
        + "SELECT person_id, domain_id, now() - interval '2 days', now() - interval '1 day', purpose, term_reference, function_name FROM public.domain_grant "
        + "WHERE person_id = @person AND domain_id = @domain";

    public static TheoryData<SystemWork> Works => new(Enum.GetValues<SystemWork>());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task PersonWithAGrantSeesTheDomainWithoutAFilter()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");

        Assert.Equal(("1", "2"), (await SeenAsync(world.DataSource, ContentActor.Person(reader), 1), await SeenAsync(world.DataSource, ContentActor.Person(reader), 2)));
    }

    [DatabaseFact]
    public async Task TransactionWithoutDomainSeesNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");

        Assert.Equal(string.Empty, await SeenUnderAsync(world.Database.AppConnectionString, string.Create(CultureInfo.InvariantCulture, $"person:{reader}"), domain: string.Empty));
    }

    [DatabaseFact]
    public async Task TwoPeopleInSequenceOnOneConnectionDoNotSeeEachOther()
    {
        await using var world = await ContentWorld.CreateAsync();
        var first = await world.PersonAsync("zqx-active");
        var second = await world.PersonAsync("zqx-curator");
        _ = await world.ScalarAsync(Revoke, ("person", first), ("domain", 2));
        _ = await world.ScalarAsync(Revoke, ("person", second), ("domain", 1));
        await using var oneConnection = NpgsqlDataSource.Create(
            new NpgsqlConnectionStringBuilder(world.Database.AppConnectionString) { Pooling = true, MaxPoolSize = 1, Timeout = 3 }.ConnectionString);

        var seen = (await SeenAsync(oneConnection, ContentActor.Person(first), 1), await SeenAsync(oneConnection, ContentActor.Person(second), 1),
            await SeenAsync(oneConnection, ContentActor.Person(second), 2), await SeenAsync(oneConnection, ContentActor.Person(first), 2));

        Assert.Equal(("1", string.Empty, "2", string.Empty), seen);
    }

    /// <summary>
    /// The connection goes back to the pool and the next borrower gets the same session (#1313): neither a declaration made for the whole session by an earlier borrower nor the one
    /// of a transaction that ended on it reaches the next borrower, who sees no actor, no domain and no row.
    /// </summary>
    [DatabaseFact]
    public async Task DeclarationDoesNotOutliveItsBorrowerOnAPooledConnection()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        await using var oneConnection = NpgsqlDataSource.Create(
            new NpgsqlConnectionStringBuilder(world.Database.AppConnectionString) { Pooling = true, MaxPoolSize = 1, Timeout = 3 }.ConnectionString);
        int first;
        await using (var borrowed = await oneConnection.OpenConnectionAsync(Token))
        {
            await using var declare = new NpgsqlCommand(
                "SELECT pg_backend_pid(), pg_catalog.set_config('app.actor', @actor, false), pg_catalog.set_config('app.domain', '1', false)", borrowed);
            _ = declare.Parameters.AddWithValue("actor", string.Create(CultureInfo.InvariantCulture, $"person:{reader}"));
            first = (int)(await declare.ExecuteScalarAsync(Token))!;
        }

        var ended = await SeenAsync(oneConnection, ContentActor.Person(reader), 2);
        await using var next = await oneConnection.OpenConnectionAsync(Token);
        await using var left = new NpgsqlCommand(LeftOnTheConnection, next);

        Assert.Equal(("2", string.Create(CultureInfo.InvariantCulture, $"{first}||||")), (ended, (string)(await left.ExecuteScalarAsync(Token))!));
    }

    /// <summary>
    /// The declaration of a transaction ends with it, even when it commits and the session goes on with no reset by the pool: the next borrower of the same session sees no actor,
    /// no domain and no row, which only a declaration local to the transaction leaves.
    /// </summary>
    [DatabaseFact]
    public async Task DeclarationEndsWithItsCommittedTransactionOnASessionThePoolDoesNotReset()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");

        var (seen, expected, left) = await CommittedThenLeftAsync(world, unreset => ContentTransaction.BeginAsync(unreset, ContentActor.Person(reader), 1, Token));

        Assert.Equal(("1", expected), (seen, left));
    }

    /// <summary>The declaration of a work of the system, with its scope, ends with its transaction too, on the same session the pool does not reset.</summary>
    [DatabaseFact]
    public async Task SystemDeclarationEndsWithItsCommittedTransactionOnASessionThePoolDoesNotReset()
    {
        await using var world = await ContentWorld.CreateAsync();

        var (seen, expected, left) = await CommittedThenLeftAsync(world, unreset => ContentTransaction.BeginSystemAsync(unreset, SystemWork.GuaranteeCheck, 1, Token));

        Assert.Equal(("1", expected), (seen, left));
    }

    [DatabaseFact]
    public async Task OwnerCredentialFollowsTheSameRule()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        _ = await world.ScalarAsync(Revoke, ("person", reader), ("domain", 2));
        await using var owner = NpgsqlDataSource.Create(world.Database.OwnerConnectionString);

        Assert.Equal(("1", string.Empty), (await SeenAsync(owner, ContentActor.Person(reader), 1), await SeenAsync(owner, ContentActor.Person(reader), 2)));
    }

    [DatabaseFact]
    public async Task PersonWithoutAGrantSeesNothingEvenDeclaringTheDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        _ = await world.ScalarAsync(Revoke, ("person", reader), ("domain", 1));

        Assert.Equal(string.Empty, await SeenAsync(world.DataSource, ContentActor.Person(reader), 1));
    }

    [DatabaseFact]
    public async Task RevokedGrantClosesTheDatabaseOnTheNextTransaction()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var before = await SeenAsync(world.DataSource, ContentActor.Person(reader), 1);

        _ = await world.ScalarAsync(Revoke, ("person", reader), ("domain", 1));

        Assert.Equal(("1", string.Empty), (before, await SeenAsync(world.DataSource, ContentActor.Person(reader), 1)));
    }

    [DatabaseFact]
    public async Task ExpiredGrantGivesNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        _ = await world.ScalarAsync(Revoke, ("person", reader), ("domain", 1));
        _ = await world.ScalarAsync(Expired, ("person", reader), ("domain", 1));

        Assert.Equal(string.Empty, await SeenAsync(world.DataSource, ContentActor.Person(reader), 1));
    }

    [Fact]
    public void PersonIsAPositiveIdentifier() =>
        Assert.Equal(["personId", "personId"], new long[] { 0, -1 }.Select(id => Assert.Throws<ArgumentOutOfRangeException>(() => ContentActor.Person(id)).ParamName));

    [DatabaseTheory]
    [MemberData(nameof(Works))]
    public async Task SystemWorkDeclaredByNameStillRuns(SystemWork work)
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.ScalarAsync("UPDATE public.domain_grant SET revoked_at = now()");

        Assert.Equal("1", await SeenAsync(world.DataSource, ContentActor.Of(work), 1));
    }

    [DatabaseTheory]
    [InlineData("system:zqx-unknown")]
    [InlineData("system:")]
    [InlineData("person:zqx")]
    [InlineData("person:0")]
    [InlineData("system:event_domain")]
    public async Task ActorOffTheListSeesNothing(string actor)
    {
        await using var world = await ContentWorld.CreateAsync();

        Assert.Equal(string.Empty, await SeenUnderAsync(world.Database.AppConnectionString, actor, domain: "1"));
    }

    [DatabaseFact]
    public async Task TransactionWithoutActorSeesNothing()
    {
        await using var world = await ContentWorld.CreateAsync();

        Assert.Equal((string.Empty, string.Empty),
            (await SeenUnderAsync(world.Database.AppConnectionString, actor: string.Empty, domain: "1"), await SeenUnderAsync(world.Database.OwnerConnectionString, actor: string.Empty, domain: "1")));
    }

    [DatabaseFact]
    public async Task DeactivatedPersonSeesNothingEvenWithAGrantInForce()
    {
        await using var world = await ContentWorld.CreateAsync();
        var gone = await world.PersonAsync("zqx-gone");
        var grants = await world.ScalarAsync(GrantsInForce, ("person", gone), ("domain", 1));

        Assert.Equal((1L, string.Empty), (grants, await SeenAsync(world.DataSource, ContentActor.Person(gone), 1)));
    }

    /// <summary>
    /// The work that finds the domain of an event is the database's own: a session that names it does not get the domain, not by reading the table and not through a function of
    /// the owner that reads the items under the domain of the session.
    /// </summary>
    [DatabaseFact]
    public async Task SessionNamingTheEventDomainWorkReachesNothingThroughAFunctionOfTheOwner()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("zqx-bruto"), Token);

        var reached = (await SeenUnderAsync(world.Database.AppConnectionString, "system:event_domain", "1", ItemsOfTheBatch),
            await SeenUnderAsync(world.Database.AppConnectionString, "system:event_domain", "1", ItemsOfTheBatch, Guid.NewGuid().ToString()),
            await SeenUnderAsync(world.Database.AppConnectionString, "system:guarantee_check", "1", ItemsOfTheBatch));

        Assert.Equal(("0", "0", "1"), reached);
    }

    /// <summary>
    /// Runs the transaction opened by <paramref name="begin"/> over a session the pool does not reset, reads what it sees and commits; then answers what the next borrower of
    /// the same session finds, with what an empty session would show.
    /// </summary>
    private static async Task<(string Seen, string Empty, string Left)> CommittedThenLeftAsync(ContentWorld world, Func<NpgsqlDataSource, Task<ContentTransaction>> begin)
    {
        await using var unreset = NpgsqlDataSource.Create(
            new NpgsqlConnectionStringBuilder(world.Database.AppConnectionString) { Pooling = true, MaxPoolSize = 1, Timeout = 3, NoResetOnClose = true }.ConnectionString);
        string seen;
        int session;
        await using (var transaction = await begin(unreset))
        {
            await using var read = transaction.CreateCommand(Seen);
            seen = (string)(await read.ExecuteScalarAsync(Token))!;
            await using var process = transaction.CreateCommand("SELECT pg_backend_pid()");
            session = (int)(await process.ExecuteScalarAsync(Token))!;
            await transaction.CommitAsync(Token);
        }

        await using var next = await unreset.OpenConnectionAsync(Token);
        await using var left = new NpgsqlCommand(LeftOnTheConnection, next);
        return (seen, string.Create(CultureInfo.InvariantCulture, $"{session}||||"), (string)(await left.ExecuteScalarAsync(Token))!);
    }

    private static async Task<string> SeenAsync(NpgsqlDataSource dataSource, ContentActor actor, int domainId)
    {
        await using var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, Token);
        await using var seen = transaction.CreateCommand(Seen);
        return (string)(await seen.ExecuteScalarAsync(Token))!;
    }

    /// <summary>
    /// What a transaction sees, by the statement given or else the batches, when it declares, by hand, the actor and the domain given, an empty one meaning none, and the token
    /// of the probe given, a forged one, or else none.
    /// </summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statement is a literal of the calling test, never input.")]
    private static async Task<string> SeenUnderAsync(string connectionString, string actor, string domain, string statement = Seen, string probe = "")
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Token);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var declare = new NpgsqlCommand(
            "SELECT pg_catalog.set_config('app.actor', @actor, true), pg_catalog.set_config('app.domain', @domain, true), pg_catalog.set_config('app.event_domain_probe', @probe, true)",
            connection,
            transaction);
        _ = declare.Parameters.AddWithValue("actor", actor);
        _ = declare.Parameters.AddWithValue("probe", probe);
        _ = declare.Parameters.AddWithValue("domain", domain);
        _ = await declare.ExecuteScalarAsync(Token);
        await using var seen = new NpgsqlCommand(statement, connection, transaction);
        return (string)(await seen.ExecuteScalarAsync(Token))!;
    }
}
