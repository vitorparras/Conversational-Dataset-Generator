using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Dating;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>A migrated database of its own with two domains, a person who is active and one who is not, and the path of protected content over a synthetic key.</summary>
internal sealed class ContentWorld : IAsyncDisposable
{
    private readonly SyntheticCustody custody;

    internal ContentWorld(ScratchDatabase database, NpgsqlDataSource dataSource, SyntheticCustody custody, ContentActor actor)
    {
        Database = database;
        DataSource = dataSource;
        this.custody = custody;
        Actor = actor;
        RealWriter = new ContentWriter(dataSource, custody.Content).As(actor);
        Writer = new SeededWriter(RealWriter);
        Reader = new ProtectedContentReader(dataSource, custody.Content, new CustodyChain(dataSource));
    }

    /// <summary>The event of an emptying of the item @id, by the curator, as the database ties a change of the content to it (migration 0018).</summary>
    public const string EmptiedEvent = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "VALUES (3, false, 'item_text', @id, 'item_emptied', 'contract_requirement', 'zqx-1')";

    /// <summary>The same event, for the statement that names the item as @item.</summary>
    public const string EmptiedEventOfItem = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason, reference) "
        + "VALUES (3, false, 'item_text', @item, 'item_emptied', 'contract_requirement', 'zqx-1')";

    /// <summary>The event of a rotation to the epoch @epoch, by the system.</summary>
    public const string RotatedEvent = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
        + "VALUES (NULL, true, 'content_epoch', @epoch, 'epoch_rotated', 'administrative_act')";

    /// <summary>The event of a batch of keys of the domain @domain wrapped again, by the system.</summary>
    public const string RewrappedEvent = "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) "
        + "VALUES (NULL, true, 'domain', @domain, 'domain_rewrapped', 'administrative_act')";

    public ScratchDatabase Database { get; }

    /// <summary>Who the helpers of the world act as: the active person, who holds a grant in both domains, and not a work of the system that would see any domain.</summary>
    public ContentActor Actor { get; }

    public NpgsqlDataSource DataSource { get; }

    /// <summary>The writer as the system has it, which adds content only to a batch that is open; <see cref="Writer" /> adds into a batch accepted at creation.</summary>
    public ActingWriter RealWriter { get; }

    public SeededWriter Writer { get; }

    public ProtectedContentReader Reader { get; }

    public ContentEmptier Emptier => new(DataSource);

    /// <summary>The store of the shift of the dates, over the custody of the world.</summary>
    public DateShifts DateShifts => new(DataSource, custody.Content);

    /// <summary>The store of the requests to reverse a marker, over the custody of the world and the clock of the system, which the database's own clock agrees with.</summary>
    public ReversalRequests ReversalRequests => new(DataSource, custody.Content, TimeProvider.System);

    /// <summary>The decisions of criterion, sealed with the custody of the world.</summary>
    public CriterionDecisions Criteria => new(DataSource, custody.Content);

    /// <summary>The glossary, sealed with the custody of the world.</summary>
    public GlossaryEntries Glossary => GlossaryWith(custody);

    /// <summary>The queue of the entries still to be checked against the material, over the custody of the world.</summary>
    public GlossaryChecking Checking => CheckingWith(custody);

    /// <summary>The doubts about a term, sealed with the custody of the world.</summary>
    public GlossaryDoubts Doubts => DoubtsWith(custody);

    /// <summary>The requests to export, sealed with the custody of the world.</summary>
    public ExportRequests ExportRequests => new(DataSource, custody.Content, TimeProvider.System);

    /// <summary>The decisions on the requests to export.</summary>
    public ExportDecisions ExportDecisions => new(DataSource, TimeProvider.System);

    /// <summary>The productions of the exports, over the chain of the world.</summary>
    public ExportRuns ExportRuns => new(DataSource, new CustodyVerifier(DataSource, TimeProvider.System), TimeProvider.System);

    /// <summary>The releases of what the audit found, over the clock of the machine.</summary>
    public ExportReleases ExportReleases => new(DataSource, TimeProvider.System);

    /// <summary>The deliveries of the exports, over the chain of the world.</summary>
    public ExportDeliveries ExportDeliveries => new(DataSource, new CustodyVerifier(DataSource, TimeProvider.System), TimeProvider.System);

    /// <summary>The reader of the requests to export, opening with the custody of the world.</summary>
    public ExportRequestReader ExportRequestReader => new(DataSource, custody.Content, new CustodyChain(DataSource));

    /// <summary>The reader of the requests to reverse a marker, over the reader of the world and the clock of the system.</summary>
    public ReversalRequestReader ReversalRequestReader => new(DataSource, Reader);

    /// <summary>The revelation of the requests, over the reading of the world and the clock of the machine.</summary>
    public ReversalRevelations ReversalRevelations => new(DataSource, Reader, TimeProvider.System);

    /// <summary>The path of protected content over the custody of the world, which seals what a test writes.</summary>
    public ProtectedContent Content => custody.Content;

    /// <summary>The labels the world holds, which a custody of other epochs shares.</summary>
    public static IReadOnlyList<string> Labels { get; } =
        ["texto-bruto/1/v1", "mapa-reversao/1/v1", "deslocamento-datas/1/v1", "texto-bruto/2/v1", "mapa-reversao/2/v1", "deslocamento-datas/2/v1"];

    /// <summary>The keys of the rows, to unwrap what the world stored.</summary>
    public ItemKeys Keys => custody.Keys;

    /// <summary>A reader of the world's database that opens content with the custody given instead of the world's own.</summary>
    public ProtectedContentReader ReaderWith(SyntheticCustody other) => new(DataSource, other.Content, new CustodyChain(DataSource));

    /// <summary>The glossary of the world's database, sealed and opened with the custody given instead of the world's own.</summary>
    public GlossaryEntries GlossaryWith(SyntheticCustody other) => new(DataSource, other.Content);

    /// <summary>The queue of the entries still to be checked against the material, opened with the custody given instead of the world's own.</summary>
    public GlossaryChecking CheckingWith(SyntheticCustody other) => new(DataSource, other.Content, new ExampleCheck(DataSource, ReaderWith(other)));

    /// <summary>The doubts of the world's database, sealed and opened with the custody given instead of the world's own.</summary>
    public GlossaryDoubts DoubtsWith(SyntheticCustody other) => new(DataSource, other.Content, TimeProvider.System);

    /// <param name="seeded">Whether the world holds a batch accepted for each domain, which the tests that are not about batches write into; a world of the batches holds none.</param>
    public static async Task<ContentWorld> CreateAsync(bool seeded = true)
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            "INSERT INTO public.domain (name) VALUES ('zqx-domain-a'), ('zqx-domain-b')",
            "INSERT INTO public.person (name, function_name) VALUES ('zqx-active', 'Anotação'), ('zqx-gone', 'Anotação'), ('zqx-curator', 'Curadoria do acervo')");
        await database.RunAsOwnerAsync(SeededGrants.FollowingTheRegistry);
        // Deactivated after the grants, so that zqx-gone holds one: the database hides the domain from it all the same, and the chain refuses what it would record.
        await database.RunAsOwnerAsync("UPDATE public.person SET active = false WHERE name = 'zqx-gone'");
        if (seeded)
        {
            await SeededBatches.SeedAsync(database, 1, 2);
        }

        var active = long.Parse(Assert.Single(await database.FirstColumnAsOwnerAsync("SELECT id::text FROM public.person WHERE name = 'zqx-active'")), System.Globalization.CultureInfo.InvariantCulture);
        var custody = SyntheticCustody.Holding(Labels);
        return new ContentWorld(database, NpgsqlDataSource.Create(database.AppConnectionString), custody, ContentActor.Person(active));
    }

    /// <summary>Two events in the chain, one of them changed outside the system, and a verification that failed and was recorded: from then on the chain is broken.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statement is a literal, never input.")]
    public async Task BreakTheChainAsync()
    {
        var chain = new CustodyChain(DataSource);
        foreach (var item in new long[] { 1, 2 })
        {
            var added = CustodyEvent.Of(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Person, item), CustodyStep.PersonCreated, CustodyReason.AdministrativeAct);
            Assert.Equal(CustodyOutcome.Appended, (await chain.AppendAsync(added, TestContext.Current.CancellationToken)).Outcome);
        }

        var name = new NpgsqlConnectionStringBuilder(Database.AppConnectionString).Database;
        var connectionString = new NpgsqlConnectionStringBuilder((await PostgresFixture.SharedAsync()).SuperuserConnectionString) { Database = name, Pooling = false }.ConnectionString;
        await using (var connection = await Sql.OpenAsync(connectionString))
        {
            await using var command = new NpgsqlCommand(
                "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; UPDATE public.custody_event SET item_id = item_id + 1 WHERE sequence = 1; "
                + "ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed",
                connection);
            _ = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var failed = await new CustodyVerifier(DataSource, TimeProvider.System).VerifyAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, failed.FirstInconsistent?.Sequence);
    }

    /// <summary>An item of the first domain with a pseudonymized text, assigned to who annotates in it.</summary>
    public async Task<long> AssignedItemAsync()
    {
        var item = await Writer.AddPseudonymizedItemAsync(1, PseudonymizedTexts.Holding(PseudonymizedTexts.Draw(1)), TestContext.Current.CancellationToken);
        await SeededAssignments.EveryoneAsync(Database, 1);
        return item;
    }

    /// <summary>The clearance of the item of the first domain, as who annotates in it reads it before the text.</summary>
    public async Task<long> ClearanceAsync(long item) =>
        Assert.NotNull(await new Annotations(DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(1, 1, item, TestContext.Current.CancellationToken));

    /// <summary>Raises a doubt about the term on an assigned item, one of its own, as who annotates in the first domain, and answers the identifier of the doubt.</summary>
    public async Task<long> RaiseDoubtAsync(string term) => await RaiseDoubtAsync(term, await AssignedItemAsync());

    /// <summary>Raises a doubt about the term on the item given, which is assigned to who annotates in the first domain, and answers the identifier of the doubt.</summary>
    public async Task<long> RaiseDoubtAsync(string term, long item)
    {
        Assert.Equal(GlossaryDoubtOutcome.Raised, await Doubts.RaiseAsync(1, 1, new(item, await ClearanceAsync(item), term), TestContext.Current.CancellationToken));
        return (long)(await AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.glossary_doubt"))!;
    }

    /// <summary>The identifier of the person with the name given, as the owner.</summary>
    public async Task<long> PersonAsync(string name) =>
        (long)(await ScalarAsync("SELECT id FROM public.person WHERE name = @name", ("name", name)))!;

    /// <summary>The sealed bytes the column holds for the row, read as the application under the domain, without opening them.</summary>
    public async Task<byte[]> StoredAsync(int domainId, string statement, long id)
    {
        await using var transaction = await ContentTransaction.BeginAsync(DataSource, Actor, domainId, TestContext.Current.CancellationToken);
        await using var command = transaction.CreateCommand(statement);
        _ = command.Parameters.AddWithValue("id", id);
        return (byte[])(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>The first value of the first row of the statement, as the application and under the domain.</summary>
    public Task<object?> InDomainAsync(int domainId, string statement, params (string Name, object Value)[] parameters) =>
        InDomainAsync(Actor, domainId, statement, parameters);

    /// <summary>As the statement of <c>InDomainAsync</c>, declared by the actor given.</summary>
    public Task<object?> InDomainAsync(ContentActor actor, int domainId, string statement, params (string Name, object Value)[] parameters) =>
        InDomainAsync(Database.AppConnectionString, actor, domainId, (null, statement), parameters);

    /// <summary>As the statement of <c>InDomainAsync</c>, in the transaction in which the statement <paramref name="before"/> ran first, such as the event a change needs.</summary>
    public Task<object?> InDomainAfterAsync(string before, int domainId, string statement, params (string Name, object Value)[] parameters) =>
        InDomainAsync(Database.AppConnectionString, Actor, domainId, (before, statement), parameters);

    /// <summary>As <see cref="InDomainAfterAsync"/>, as the owner of the database.</summary>
    public Task<object?> OwnerInDomainAfterAsync(string before, int domainId, string statement, params (string Name, object Value)[] parameters) =>
        InDomainAsync(Database.OwnerConnectionString, Actor, domainId, (before, statement), parameters);

    /// <summary>The first value of the first row of the statement, as the owner of the database and under the domain; the owner is held to the row policy too.</summary>
    public Task<object?> OwnerInDomainAsync(int domainId, string statement, params (string Name, object Value)[] parameters) =>
        InDomainAsync(Database.OwnerConnectionString, Actor, domainId, (null, statement), parameters);

    /// <summary>
    /// As <see cref="OwnerInDomainAsync"/>, as the superuser, which no row policy holds: a count over the items of an open batch, which the owner does not see, reads this way.
    /// </summary>
    public Task<object?> AsSuperuserInDomainAsync(int domainId, string statement, params (string Name, object Value)[] parameters) =>
        InDomainAsync(Database.SuperuserConnectionString, Actor, domainId, (null, statement), parameters);

    /// <summary>Checks every entry of the domain that waits, as the service does, until none does.</summary>
    public async Task CheckGlossaryAsync(int domainId = 1)
    {
        while (await Checking.StepAsync(domainId, TestContext.Current.CancellationToken) is not null)
        {
            // Each step checks one entry; nothing else is left to do with it.
        }
    }

    /// <summary>The first value of the first row of the statement, as the owner.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling tests, never input.")]
    public async Task<object?> ScalarAsync(string statement, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Sql.OpenAsync(Database.OwnerConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        var result = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return result is DBNull ? null : result;
    }

    /// <summary>
    /// Runs the statement as the superuser, which no row policy holds: the owner does not see the items of an open batch it did not write, so a change to them that a test sets up
    /// goes this way. Answers the rows the statement changed, so that the test knows the change was made.
    /// </summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling tests, never input.")]
    public async Task<int> AsSuperuserAsync(string statement, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Sql.OpenAsync(Database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling tests, never input.")]
    private static async Task<object?> InDomainAsync(
        string connectionString, ContentActor actor, int domainId, (string? Before, string Statement) statements, (string Name, object Value)[] parameters)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var transaction = await ContentTransaction.BeginAsync(dataSource, actor, domainId, TestContext.Current.CancellationToken);
        if (statements.Before is not null)
        {
            await using var first = transaction.CreateCommand(statements.Before);
            foreach (var (name, value) in parameters.Where(parameter => statements.Before.Contains("@" + parameter.Name, StringComparison.Ordinal)))
            {
                _ = first.Parameters.AddWithValue(name, value);
            }

            _ = await first.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await using var command = transaction.CreateCommand(statements.Statement);
        foreach (var (name, value) in parameters.Where(parameter => statements.Statement.Contains("@" + parameter.Name, StringComparison.Ordinal)))
        {
            _ = command.Parameters.AddWithValue(name, value);
        }

        var result = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
        return result is DBNull ? null : result;
    }

    public async ValueTask DisposeAsync()
    {
        await DataSource.DisposeAsync();
        custody.Dispose();
        await Database.DisposeAsync();
    }
}
