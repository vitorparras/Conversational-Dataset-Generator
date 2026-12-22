using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>
/// The access of the clearance to an item, recorded by the writer: each item written with a version is cleared with its values and one event item_cleared by the system, in the same
/// transaction, and an item with no version takes neither. The clearance and its event go together or not at all, either refused; a write whose event loses the tip of the chain
/// is tried again whole and, after the last try, is a collision with nothing written, while any other uniqueness refused is no collision. Each test has a database of its own.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemClearanceCustodyTests
{
    private const string Contested = "ERRCODE = '23505', CONSTRAINT = 'custody_event_previous_digest_key'";
    private const string ContestedSequence = "ERRCODE = '23505', CONSTRAINT = 'custody_event_pkey'";
    private const string OtherUnique = "ERRCODE = '23505', CONSTRAINT = 'zqx_other_key'";
    private const string Refusal = "ERRCODE = 'P0001'";
    private const string Serialization = "ERRCODE = '40001'";

    /// <summary>
    /// The least the database sees from a refused try to the start of the connection of the next one, in microseconds: a wait of ten milliseconds at least, less one of the timer.
    /// </summary>
    private const long OneWait = 9_000;

    private const string OfTheClearance = "WHEN (NEW.step = 'item_cleared')";
    private const string Nothing = "0,0,0,0";
    private const string InsertClearance = "INSERT INTO content.item_cleared (domain_id, item_id, version) VALUES (@domain, @item, @version)";

    private const string ClearanceEvents =
        "SELECT coalesce(string_agg(item_kind || ',' || item_id || ',' || reason || ',' || coalesce(reference, '-') || ',' || actor_system || ',' || coalesce(actor_person_id::text, '-'), "
        + "';' ORDER BY sequence), '') FROM public.custody_event WHERE step = 'item_cleared'";

    /// <summary>The items, the maps, the clearances and the events of the clearance the database holds, read as the superuser, which no row policy holds.</summary>
    private const string Left =
        "SELECT (SELECT count(*) FROM content.item_text) || ',' || (SELECT count(*) FROM content.reversal_map) || ',' || (SELECT count(*) FROM content.item_cleared) || ',' "
        + "|| (SELECT count(*) FROM public.custody_event WHERE step = 'item_cleared')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EachItemWrittenWithAVersionIsClearedForItWithOneEventOfTheSystemWithNoReference()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        var item = await IngestionWorld.AddItemAsync(world, batch);
        var pseudonymized = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);

        Assert.Equal(
            ($"item_text,{item},content_read,-,true,-;item_text,{pseudonymized},content_read,-,true,-", $"{ItemTexts.Version};{ItemTexts.Version}"),
            (await world.ScalarAsync(ClearanceEvents),
                await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, "SELECT string_agg(version, ';' ORDER BY item_id) FROM content.item_cleared")));
    }

    [DatabaseFact]
    public async Task AnItemWrittenWithNoVersionTakesNeitherTheClearanceNorItsEvent()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);

        _ = await world.RealWriter.AddItemTextAsync(IngestionWorld.Domain, batch, ItemTexts.Of("texto bruto sintetico zqx"), Token);

        Assert.Equal(("1,0,0,0", string.Empty), (await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, Left), await world.ScalarAsync(ClearanceEvents)));
    }

    // The clearance is written by its values: a row of another domain than the declared one is the row policy's to refuse, and a row of the declared domain for an item of another, the trigger's.
    [DatabaseTheory]
    [InlineData(IngestionWorld.Domain, "42501")]
    [InlineData(2, "CE005")]
    public async Task AClearanceUnderAnotherDomainIsRefusedWhicheverDomainTheRowNames(int rowDomain, string refusal)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var item = await IngestionWorld.AddItemAsync(world, await IngestionWorld.OpenAsync(world));

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => world.InDomainAsync(2, InsertClearance, ("domain", rowDomain), ("item", item), ("version", ItemTexts.Version)));

        Assert.Equal(refusal, refused.SqlState);
    }

    // Each of the three cases below breaks one condition of the trigger in the domain of the item, and the database is left with no clearance at all.
    [DatabaseFact]
    public async Task AClearanceInATransactionOtherThanTheWriteOfTheItemIsRefused()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var item = await IngestionWorld.AddItemAsync(world, await IngestionWorld.OpenAsync(world));
        Assert.Equal(1, await world.AsSuperuserAsync("DELETE FROM content.item_cleared"));

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => world.InDomainAsync(IngestionWorld.Domain, InsertClearance, ("domain", IngestionWorld.Domain), ("item", item), ("version", ItemTexts.Version)));

        Assert.Equal(("CE005", "item_cleared", 0L), (refused.SqlState, refused.TableName, await ClearancesAsync(world)));
    }

    [DatabaseFact]
    public async Task AClearanceInTheWriteOfTheItemForAVersionOtherThanTheOneItHoldsIsRefusedWithTheWrite()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await ClearWithAsync(world, "AFTER INSERT", new string('0', 64));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => IngestionWorld.AddItemAsync(world, batch));

        Assert.Equal(("CE005", "item_cleared", Nothing), (refused.SqlState, refused.TableName, await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, Left)));
    }

    // An emptied item holds no version (item_text_emptied), so this clearance fails by the version as well as by the emptying.
    [DatabaseFact]
    public async Task AClearanceInTheEmptyingOfTheItemIsRefusedWithTheEmptying()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddPseudonymizedItemAsync(
            IngestionWorld.Domain, ItemTexts.PseudonymizedItem("texto bruto zqx", "texto sanitizado zqx", "texto pseudonimizado zqx"), Token);
        _ = await world.AsSuperuserAsync("DELETE FROM content.item_cleared");
        _ = await ClearWithAsync(world, "AFTER UPDATE OF emptied_at", ItemTexts.Version);
        var curator = await world.PersonAsync("zqx-curator");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(curator), IngestionWorld.Domain, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token));

        Assert.Equal(("CE005", "item_cleared", 0L), (refused.SqlState, refused.TableName, await ClearancesAsync(world)));
    }

    [DatabaseTheory]
    [InlineData("public.custody_event", OfTheClearance, false)]
    [InlineData("public.custody_event", OfTheClearance, true)]
    [InlineData("content.item_cleared", "", false)]
    [InlineData("content.item_cleared", "", true)]
    public async Task AClearanceOrItsEventRefusedLeavesNeitherTheItemNorItsMapNorTheOther(string table, string condition, bool pseudonymized)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await RefuseAsync(world, (table, condition), Refusal);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => WriteAsync(world, batch, pseudonymized));

        Assert.Equal((PostgresErrorCodes.RaiseException, 1L, Nothing), (refused.SqlState, await TriesAsync(world), await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, Left)));
    }

    [DatabaseTheory]
    [InlineData(Contested, false)]
    [InlineData(Contested, true)]
    [InlineData(ContestedSequence, false)]
    [InlineData(ContestedSequence, true)]
    public async Task AWriteWhoseEventLosesTheTipOfTheChainAtEveryTryIsACollisionAfterTenAndLeavesNothing(string error, bool pseudonymized)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await RefuseAsync(world, ("public.custody_event", OfTheClearance), error);

        _ = await Assert.ThrowsAsync<CustodyCollisionException>(() => WriteAsync(world, batch, pseudonymized));

        Assert.Equal((10L, Nothing), (await TriesAsync(world), await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, Left)));
    }

    [Fact]
    public void ACollisionTellsWhoeverOperatesThatNothingWasWrittenAndTheRequestCanBeRepeated() => Assert.Equal(
        "Outra gravação chegou ao mesmo elo da cadeia antes, em todas as tentativas; nada foi gravado, e o pedido pode ser repetido.",
        new CustodyCollisionException().Message);

    [DatabaseFact]
    public async Task AnyOtherUniquenessRefusedIsNotTriedAgainNorTakenForACollision()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await RefuseAsync(world, ("public.custody_event", OfTheClearance), OtherUnique);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => IngestionWorld.AddItemAsync(world, batch));

        Assert.Equal(
            (PostgresErrorCodes.UniqueViolation, "zqx_other_key", 1L, Nothing),
            (refused.SqlState, refused.ConstraintName, await TriesAsync(world), await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, Left)));
    }

    [DatabaseTheory]
    [InlineData(Contested, typeof(CustodyCollisionException))]
    [InlineData(Serialization, typeof(PostgresException))]
    public async Task AWriteTriedAgainForTheTipOfTheChainOrForTheSerializationWaitsBeforeEachNewTry(string error, Type answer)
    {
        await using var world = await IngestionWorld.CreateAsync();
        var batch = await IngestionWorld.OpenAsync(world);
        _ = await RefuseTimingAsync(world, error);

        var thrown = await Record.ExceptionAsync(() => IngestionWorld.AddPseudonymizedItemAsync(world, batch));

        Assert.Equal(
            (answer, 10L, Nothing, 0L),
            (thrown?.GetType(), await TriesAsync(world), await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, Left), await SameConnectionTriesAsync(world)));
        Assert.InRange(await ShortestWaitAsync(world), OneWait, long.MaxValue);
    }

    private static Task<long> WriteAsync(ContentWorld world, long batch, bool pseudonymized) =>
        pseudonymized ? IngestionWorld.AddPseudonymizedItemAsync(world, batch) : IngestionWorld.AddItemAsync(world, batch);

    /// <summary>
    /// Makes every insert into the table, of the rows the condition picks, fail with the error given, counting each try in a sequence that the rollback does not undo, by the superuser.
    /// </summary>
    private static Task<int> RefuseAsync(ContentWorld world, (string Table, string Condition) rows, string error) => world.AsSuperuserAsync(
        "CREATE SEQUENCE public.zqx_tries; "
        + "CREATE FUNCTION public.zqx_refused() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + $"BEGIN PERFORM pg_catalog.nextval('public.zqx_tries'); RAISE EXCEPTION 'zqx' USING {error}; END $f$; "
        + $"CREATE TRIGGER zqx_refused BEFORE INSERT ON {rows.Table} FOR EACH ROW {rows.Condition} EXECUTE FUNCTION public.zqx_refused()");

    /// <summary>
    /// As <see cref="RefuseAsync"/> for the event of the clearance, also keeping, in microseconds of the database and in sequences the rollback does not undo, the time and the
    /// connection (pg_backend_pid) of the last refused try, the shortest time from it to the start of the connection that writes the item of the next try, and how many next tries came
    /// on the connection of the refused one. The writer opens a connection of its own for each try; one reused would have started before the refusal and is counted, not measured.
    /// </summary>
    private static Task<int> RefuseTimingAsync(ContentWorld world, string error) => world.AsSuperuserAsync(
        "CREATE SEQUENCE public.zqx_tries; CREATE SEQUENCE public.zqx_refused_at; CREATE SEQUENCE public.zqx_shortest START WITH 9223372036854775806; "
        + "CREATE SEQUENCE public.zqx_refused_by; CREATE SEQUENCE public.zqx_same_connection; "
        + "CREATE FUNCTION public.zqx_refused() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "BEGIN PERFORM pg_catalog.nextval('public.zqx_tries'); "
        + "PERFORM pg_catalog.setval('public.zqx_refused_at', (extract(epoch FROM pg_catalog.clock_timestamp()) * 1000000)::bigint); "
        + "PERFORM pg_catalog.setval('public.zqx_refused_by', pg_catalog.pg_backend_pid()); "
        + $"RAISE EXCEPTION 'zqx' USING {error}; END $f$; "
        + "CREATE FUNCTION public.zqx_next_try() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + "DECLARE waited bigint; BEGIN IF (SELECT is_called FROM public.zqx_tries) THEN "
        + "IF pg_catalog.pg_backend_pid() = (SELECT last_value FROM public.zqx_refused_by) THEN PERFORM pg_catalog.nextval('public.zqx_same_connection'); END IF; "
        + "waited := (extract(epoch FROM (SELECT backend_start FROM pg_catalog.pg_stat_activity WHERE pid = pg_catalog.pg_backend_pid())) * 1000000)::bigint "
        + "- (SELECT last_value FROM public.zqx_refused_at); "
        + "IF waited < (SELECT last_value FROM public.zqx_shortest) THEN PERFORM pg_catalog.setval('public.zqx_shortest', GREATEST(waited, 1)); END IF; END IF; "
        + "RETURN NEW; END $f$; "
        + $"CREATE TRIGGER zqx_refused BEFORE INSERT ON public.custody_event FOR EACH ROW {OfTheClearance} EXECUTE FUNCTION public.zqx_refused(); "
        + "CREATE TRIGGER zqx_next_try BEFORE INSERT ON content.item_text FOR EACH ROW EXECUTE FUNCTION public.zqx_next_try()");

    /// <summary>
    /// The shortest time, in microseconds, the database saw from a refused try to the start of the connection of the try after it since <see cref="RefuseTimingAsync"/>, read as the
    /// superuser.
    /// </summary>
    private static async Task<long> ShortestWaitAsync(ContentWorld world) =>
        (long)(await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, "SELECT last_value FROM public.zqx_shortest"))!;

    /// <summary>How many tries after a refused one wrote their item on the connection of the refused try since <see cref="RefuseTimingAsync"/>, read as the superuser.</summary>
    private static async Task<long> SameConnectionTriesAsync(ContentWorld world) =>
        (long)(await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, "SELECT CASE WHEN is_called THEN last_value ELSE 0 END FROM public.zqx_same_connection"))!;

    /// <summary>Makes each change of an item that the event given picks clear the item for the version given, in the transaction of the change, by the superuser.</summary>
    private static Task<int> ClearWithAsync(ContentWorld world, string when, string version) => world.AsSuperuserAsync(
        "CREATE FUNCTION public.zqx_clear() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + $"BEGIN INSERT INTO content.item_cleared (domain_id, item_id, version) VALUES (NEW.domain_id, NEW.id, '{version}'); RETURN NULL; END $f$; "
        + $"CREATE TRIGGER zqx_clear {when} ON content.item_text FOR EACH ROW EXECUTE FUNCTION public.zqx_clear()");

    /// <summary>The clearances the database holds, read as the superuser, which no row policy holds.</summary>
    private static async Task<long> ClearancesAsync(ContentWorld world) =>
        (long)(await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, "SELECT count(*) FROM content.item_cleared"))!;

    /// <summary>How many times the refused insert was tried since <see cref="RefuseAsync"/>, read as the superuser.</summary>
    private static async Task<long> TriesAsync(ContentWorld world) =>
        (long)(await world.AsSuperuserInDomainAsync(IngestionWorld.Domain, "SELECT CASE WHEN is_called THEN last_value ELSE 0 END FROM public.zqx_tries"))!;
}
