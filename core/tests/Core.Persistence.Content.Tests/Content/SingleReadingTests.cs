using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The text of an item opened from a page that saw a count of its readings (issue 1330): the count is taken again and the reading recorded in one transaction, under the lock of the
/// person and the item, so two openings sent at once from the same page record one reading, and the lock of one person never holds the opening of another.
/// </summary>
[Trait("Category", "Database")]
public sealed class SingleReadingTests
{
    private const string ReadingsOf = "SELECT count(*) FROM public.custody_event WHERE step = 'pseudonymized_text_read' AND actor_person_id = @person";
    private const string WaitingOnTheLock = "SELECT count(*) FROM pg_stat_activity WHERE datname = @database AND wait_event_type = 'Lock' AND wait_event = 'advisory'";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The test holds the lock of the pair, so both openings stand waiting before either counts; then each runs in turn, and the second finds the reading of the first.
    [DatabaseFact]
    public async Task TwoSimultaneousOpeningsRecordOneReading()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await ItemAsync(world);
        var person = await world.PersonAsync("zqx-active");
        await using var holder = await HolderAsync(world);
        await using var holding = await HoldAsync(holder, person, item);

        var first = Reader(world).OpenOnceAsync(ContentActor.Person(person), 1, item, 0, Token);
        var second = Reader(world).OpenOnceAsync(ContentActor.Person(person), 1, item, 0, Token);
        await WaitingAsync(world, 2);
        await holding.RollbackAsync(Token);
        var opened = await Task.WhenAll(first, second).WaitAsync(Patience, Token);

        Assert.Equal([ContentReadOutcome.Read, ContentReadOutcome.Repeated], opened.Select(read => read.Outcome).Order());
        Assert.Equal("pseudonimizado zqx", Assert.Single(opened.Single(read => read.Outcome == ContentReadOutcome.Read).Items).Text);
        Assert.Empty(opened.Single(read => read.Outcome == ContentReadOutcome.Repeated).Items);
        Assert.Equal(1L, await world.ScalarAsync(ReadingsOf, ("person", person)));
    }

    // While the pair of one person is held, the opening of another person of the same item ends; the one of the person held waits, and ends once the lock is let go.
    [DatabaseFact]
    public async Task OpeningsOfTwoPeopleDoNotWaitForEachOther()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await ItemAsync(world);
        var another = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx b", "sanitizado zqx b", "pseudonimizado zqx b"), Token);
        var held = await world.PersonAsync("zqx-active");
        var other = await world.PersonAsync("zqx-curator");
        await using var holder = await HolderAsync(world);
        await using var holding = await HoldAsync(holder, held, item);

        var waiting = Reader(world).OpenOnceAsync(ContentActor.Person(held), 1, item, 0, Token);
        await WaitingAsync(world, 1);
        var free = await Reader(world).OpenOnceAsync(ContentActor.Person(other), 1, item, 0, Token).WaitAsync(Patience, Token);
        // The lock is of the pair: the person who waits on one item still opens another.
        var elsewhere = await Reader(world).OpenOnceAsync(ContentActor.Person(held), 1, another, 0, Token).WaitAsync(Patience, Token);
        var stillWaiting = !waiting.IsCompleted;
        await holding.RollbackAsync(Token);
        var released = await waiting.WaitAsync(Patience, Token);

        Assert.Equal((ContentReadOutcome.Read, ContentReadOutcome.Read, true, ContentReadOutcome.Read), (free.Outcome, elsewhere.Outcome, stillWaiting, released.Outcome));
        Assert.Equal((1L, 2L), (await world.ScalarAsync(ReadingsOf, ("person", other)), await world.ScalarAsync(ReadingsOf, ("person", held))));
    }

    private static MaterialReader Reader(ContentWorld world) => new(world.DataSource, world.Content);

    private static Task<long> ItemAsync(ContentWorld world) =>
        world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), Token);

    private static async Task<NpgsqlConnection> HolderAsync(ContentWorld world)
    {
        var holder = new NpgsqlConnection(world.Database.SuperuserConnectionString);
        await holder.OpenAsync(Token);
        return holder;
    }

    // The lock the opening takes, by the statement it runs, held by a transaction of the test until it rolls back.
    private static async Task<NpgsqlTransaction> HoldAsync(NpgsqlConnection holder, long person, long item)
    {
        var holding = await holder.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand(MaterialReader.PairLock, holder, holding);
        _ = hold.Parameters.AddWithValue("person", person);
        _ = hold.Parameters.AddWithValue("item", item);
        _ = await hold.ExecuteNonQueryAsync(Token);
        return holding;
    }

    private static async Task WaitingAsync(ContentWorld world, long openings)
    {
        await using var watcher = new NpgsqlConnection(world.Database.SuperuserConnectionString);
        await watcher.OpenAsync(Token);
        await using var command = new NpgsqlCommand(WaitingOnTheLock, watcher);
        _ = command.Parameters.AddWithValue("database", new NpgsqlConnectionStringBuilder(world.Database.OwnerConnectionString).Database!);
        var deadline = DateTimeOffset.UtcNow.Add(Patience);
        while ((long)(await command.ExecuteScalarAsync(Token))! < openings)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The openings never waited on the lock of the pair.");
            await Task.Delay(50, Token);
        }
    }
}
