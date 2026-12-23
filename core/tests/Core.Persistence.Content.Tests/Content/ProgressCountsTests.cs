using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Ingestion;
using Core.Persistence.Tests.Reversal;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The counts of a domain: how many items hold each condition and how many batches hold each state, of the domain of work only, read under the grant in force and recorded in the
/// chain with the grant, and never a word of the material nor a read of the table of the texts.
/// </summary>
[Trait("Category", "Database")]
public sealed class ProgressCountsTests
{
    private const string GrantOf = "SELECT 'concessao/' || id FROM public.domain_grant WHERE person_id = @person AND domain_id = @domain AND revoked_at IS NULL";
    private const string Revoke = "UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = @person";
    private const string MetricsEvents = "SELECT count(*) FROM public.custody_event WHERE step = 'metrics_read'";
    private const string MetricsEvent =
        "SELECT step || ' ' || reason || ' ' || item_kind || ' ' || item_id || ' ' || actor_person_id || ' ' || reference FROM public.custody_event WHERE step = 'metrics_read'";
    private const string ReadingEvents = "SELECT count(*) FROM public.custody_event WHERE step IN ('raw_text_read', 'sanitized_text_read', 'occurrences_read', 'pseudonymized_text_read')";

    private const string WaitingToRecord =
        "SELECT pid FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE '%INSERT INTO public.custody_event%'";
    private const string HeldByTheRecording = "SELECT count(*) FROM pg_locks WHERE pid = @pid AND granted AND mode = 'AccessShareLock' AND relation = 'content.ingestion_batch'::regclass";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task MetricsReadNoTextColumn()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        var reader = await world.PersonAsync("zqx-active");
        var sealedColumns = ContentColumns.Protected.Select(column => column.Name).Distinct(StringComparer.Ordinal).ToArray();

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, 1, null, 1, Token);

        Assert.Equal(ProgressOutcome.Read, read.Outcome);
        Assert.All([ContentQueries.ReadConditionCounts, ContentQueries.ReadBatchStateCounts], statement =>
        {
            Assert.DoesNotContain("content.item_text", statement, StringComparison.Ordinal);
            Assert.Empty(SealedColumnUse.Named(statement, sealedColumns));
        });
        Assert.Equal(["Outcome", "Conditions", "ConditionsByBatch", "Batches", "PublishedAt", "PublishedSince", "Campaign"], typeof(ProgressRead).GetProperties().Select(property => property.Name));
        Assert.Equal(0L, await world.ScalarAsync(ReadingEvents));
    }

    [DatabaseFact]
    public async Task MetricsOfTheActiveDomainOnly()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        _ = await ItemAsync(world, 1);
        _ = await ItemAsync(world, 2);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);

        var first = await counts.ReadAsync(reader, 1, null, 1, Token);
        var second = await counts.ReadAsync(reader, 2, null, 1, Token);

        Assert.Equal([KeyValuePair.Create(CollectionCondition.Held, 2L)], first.Conditions);
        Assert.Equal([KeyValuePair.Create(BatchState.Accepted, 1L)], first.Batches);
        Assert.Equal([KeyValuePair.Create(CollectionCondition.Held, 1L)], second.Conditions);
    }

    [DatabaseFact]
    public async Task ItemsAreCountedByConditionOfTheDomainOrOfOneBatch()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        var emptied = await ItemAsync(world, 1);
        var curator = await world.PersonAsync("zqx-curator");
        var emptying = await world.Emptier.EmptyAsync(new ItemEmptying(ContentActor.Person(curator), 1, emptied, EmptyingMotive.ContractRequirement, "PROT-2026/0623"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptying.Outcome);
        var (asked, marker) = await ReversalAsks.ItemAsync(world, 1);
        Assert.Equal(ReversalOutcome.Recorded, (await world.ReversalRequests.AskAsync(1, curator, ReversalAsks.Draft(asked, marker), Token)).Outcome);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);

        var ofTheDomain = await counts.ReadAsync(reader, 1, null, 1, Token);
        var ofItsBatch = await counts.ReadAsync(reader, 1, 1, 1, Token);

        var expected = new Dictionary<CollectionCondition, long> { [CollectionCondition.Held] = 1, [CollectionCondition.Emptied] = 1, [CollectionCondition.Reversal] = 1 };
        Assert.Equal(expected, ofTheDomain.Conditions);
        Assert.Equal(expected, ofItsBatch.Conditions);
        Assert.Empty(ofItsBatch.Batches);
    }

    [DatabaseFact]
    public async Task ItemsOfOneBatchAreThoseOfThatBatchAlone()
    {
        await using var world = await IngestionWorld.CreateAsync();
        var first = await AcceptedBatchAsync(world, 2);
        var second = await AcceptedBatchAsync(world, 1);
        var reader = await world.PersonAsync("zqx-active");
        var counts = new ProgressCounts(world.DataSource);

        var ofTheDomain = await counts.ReadAsync(reader, IngestionWorld.Domain, null, 1, Token);
        var ofTheFirst = await counts.ReadAsync(reader, IngestionWorld.Domain, first, 1, Token);
        var ofTheSecond = await counts.ReadAsync(reader, IngestionWorld.Domain, second, 1, Token);

        Assert.Equal([KeyValuePair.Create(CollectionCondition.Held, 3L)], ofTheDomain.Conditions);
        Assert.Equal([KeyValuePair.Create(BatchState.Accepted, 2L)], ofTheDomain.Batches);
        Assert.Equal([(first, 2L), (second, 1L)], ofTheDomain.ConditionsByBatch.OrderBy(batch => batch.Key).Select(batch => (batch.Key, batch.Value[CollectionCondition.Held])));
        Assert.Equal([KeyValuePair.Create(CollectionCondition.Held, 2L)], ofTheFirst.Conditions);
        Assert.Equal([KeyValuePair.Create(CollectionCondition.Held, 1L)], ofTheSecond.Conditions);
        Assert.Equal([second], ofTheSecond.ConditionsByBatch.Keys);
    }

    [DatabaseFact]
    public async Task BatchOfAnotherDomainIsNotFoundAndRecordsNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 2);
        var reader = await world.PersonAsync("zqx-active");

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, 1, 2, 1, Token);

        Assert.Equal((ProgressOutcome.NotFound, 0, 0L), (read.Outcome, read.Conditions.Count, await world.ScalarAsync(MetricsEvents)));
    }

    [DatabaseFact]
    public async Task MetricsReadIsRecordedWithTheGrant()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        var reader = await world.PersonAsync("zqx-active");
        var grant = await world.ScalarAsync(GrantOf, ("person", reader), ("domain", 1));

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, 1, 1, 1, Token);

        Assert.Equal(ProgressOutcome.Read, read.Outcome);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"metrics_read counts_read domain 1 {reader} {grant}/lote/1"), await world.ScalarAsync(MetricsEvent));
    }

    [DatabaseFact]
    public async Task MetricsReadAndItsRecordAreOneTransaction()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        var reader = await world.PersonAsync("zqx-active");
        await using var holder = new NpgsqlConnection(world.Database.SuperuserConnectionString);
        await holder.OpenAsync(Token);
        await using var holding = await holder.BeginTransactionAsync(Token);
        await using (var hold = new NpgsqlCommand("LOCK TABLE public.custody_event IN SHARE MODE", holder, holding))
        {
            _ = await hold.ExecuteNonQueryAsync(Token);
        }

        var reading = new ProgressCounts(world.DataSource).ReadAsync(reader, 1, null, 1, Token);
        var held = await HeldWhileRecordingAsync(world);
        await holding.RollbackAsync(Token);

        // The recording waits on the lock still holding the table of the batches its reading took: the same transaction, not one opened after.
        Assert.Equal((1L, ProgressOutcome.Read), (held, (await reading.WaitAsync(TimeSpan.FromSeconds(30), Token)).Outcome));
    }

    [DatabaseFact]
    public async Task MetricsWithoutGrantReadNothingAndRecordNothing()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        var reader = await world.PersonAsync("zqx-active");
        _ = await world.ScalarAsync(Revoke, ("person", reader));

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, 1, null, 1, Token);

        Assert.Equal((ProgressOutcome.WithoutGrant, 0, 0, 0L), (read.Outcome, read.Conditions.Count, read.Batches.Count, await world.ScalarAsync(MetricsEvents)));
    }

    [DatabaseFact]
    public async Task MetricsTheChainDoesNotRecordAreNotRecordedAndGiveNoCount()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await ItemAsync(world, 1);
        var reader = await world.PersonAsync("zqx-active");
        await world.BreakTheChainAsync();

        var read = await new ProgressCounts(world.DataSource).ReadAsync(reader, 1, null, 1, Token);

        Assert.Equal((ProgressOutcome.NotRecorded, 0, 0, 0L), (read.Outcome, read.Conditions.Count, read.Batches.Count, await world.ScalarAsync(MetricsEvents)));
    }

    [DatabaseFact]
    public async Task MetricsEventUnderTheGrantOfAnotherPersonOrDomainIsRefused()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var curator = await world.PersonAsync("zqx-curator");
        var chain = new CustodyChain(world.DataSource);

        var othersGrant = await chain.AppendAsync(CustodyEvent.MetricsRead(reader, 1, await GrantIdAsync(world, curator, 1), null), Token);
        var otherDomainsGrant = await chain.AppendAsync(CustodyEvent.MetricsRead(reader, 1, await GrantIdAsync(world, reader, 2), null), Token);

        Assert.Equal((CustodyOutcome.WithoutGrant, CustodyOutcome.WithoutGrant), (othersGrant.Outcome, otherDomainsGrant.Outcome));
        Assert.Equal(0L, await world.ScalarAsync(MetricsEvents));
    }

    [Fact]
    public void CountsWithoutADataSourceAreRefused() =>
        Assert.Throws<ArgumentNullException>(() => new ProgressCounts(null!));

    private static async Task<long> GrantIdAsync(ContentWorld world, long personId, int domainId) =>
        long.Parse(((string)(await world.ScalarAsync(GrantOf, ("person", personId), ("domain", domainId)))!)["concessao/".Length..], CultureInfo.InvariantCulture);

    private static async Task<long> AcceptedBatchAsync(ContentWorld world, int items)
    {
        var batch = await IngestionWorld.OpenAsync(world);
        for (var item = 0; item < items; item++)
        {
            _ = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
        }

        Assert.Equal(BatchOutcome.Accepted, (await IngestionWorld.AcceptAsync(world, batch)).Outcome);
        return batch;
    }

    private static async Task<long> HeldWhileRecordingAsync(ContentWorld world)
    {
        await using var watcher = new NpgsqlConnection(world.Database.SuperuserConnectionString);
        await watcher.OpenAsync(Token);
        await using var waiting = new NpgsqlCommand(WaitingToRecord, watcher);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        object? pid;
        while ((pid = await waiting.ExecuteScalarAsync(Token)) is null)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The recording of the reading never waited on the chain.");
            await Task.Delay(50, Token);
        }

        await using var held = new NpgsqlCommand(HeldByTheRecording, watcher);
        _ = held.Parameters.AddWithValue("pid", pid);
        return (long)(await held.ExecuteScalarAsync(Token))!;
    }

    private static Task<long> ItemAsync(ContentWorld world, int domainId) =>
        world.Writer.AddPseudonymizedItemAsync(domainId, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), Token);
}
