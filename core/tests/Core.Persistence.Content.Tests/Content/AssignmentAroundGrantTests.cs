using System.Data;
using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Ingestion;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The assignments while the grant behind them changes: a renewal keeps every one as it was, and a batch accepted while the grant is being written reaches the person, whichever of the
/// two began first, though neither saw the other when it began.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignmentAroundGrantTests
{
    private const string EveryAssignment =
        "SELECT string_agg(concat_ws(':', id, person_id, item_id, coalesce(removed_at::text, '-')), ',' ORDER BY id) FROM content.assignment";

    private const string HeldEvent =
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'person', 1, 'person_created', 'administrative_act')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RenewalKeepsTheAssignments()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var items = new[] { await world.ItemAsync(), await world.ItemAsync() };
        foreach (var item in items)
        {
            _ = await world.AssignAsync(item, world.First);
        }

        var curator = ContentActor.Person(world.Curator);
        var (rows, events) = (await world.AsAsync(curator, EveryAssignment), await world.EventsAsync());

        var renewed = await new DomainGrantRegistry(world.Content.DataSource)
            .RenewAsync(world.Curator, "zqx-active", "zqx-domain-a", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(60)), Token);
        _ = await world.Assignments.RemoveExpiredAsync(Token);

        Assert.Equal(DomainGrantOutcome.Renewed, renewed);
        Assert.Equal((rows, string.Join(',', items)), (await world.AsAsync(curator, EveryAssignment), await world.MineAsync(world.First)));
        Assert.Equal(events, await world.EventsAsync());
    }

    [DatabaseFact]
    public async Task GrantWrittenWhileABatchIsAcceptedReceivesItsItems()
    {
        await using var pair = await Meeting.CreateAsync();

        var mine = await pair.MineAfterAsync(pair.AcceptAsync, pair.GrantAsync);

        Assert.Equal([pair.Item], mine);
    }

    [DatabaseFact]
    public async Task BatchAcceptedWhileTheGrantIsWrittenReachesThePerson()
    {
        await using var pair = await Meeting.CreateAsync();

        var mine = await pair.MineAfterAsync(pair.GrantAsync, pair.AcceptAsync);

        Assert.Equal([pair.Item], mine);
    }

    /// <summary>A reviewed batch of one item, not accepted yet, and a person who annotates and has no grant yet.</summary>
    private sealed class Meeting : IAsyncDisposable
    {
        private readonly ContentWorld world;

        private readonly NpgsqlDataSource owner;

        private readonly long batch;

        private Meeting(ContentWorld world, long batch, long item)
        {
            this.world = world;
            this.batch = batch;
            Item = item;
            owner = NpgsqlDataSource.Create(world.Database.OwnerConnectionString);
        }

        internal long Item { get; }

        [SuppressMessage("Reliability", "CA2000", Justification = "The world goes to the meeting that is returned, which disposes it.")]
        internal static async Task<Meeting> CreateAsync()
        {
            var world = await IngestionWorld.CreateAsync();
            await world.Database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-nova', 'Anotação')");
            var batch = await IngestionWorld.OpenAsync(world);
            var item = await IngestionWorld.AddPseudonymizedItemAsync(world, batch);
            await ReviewedBatches.ReviewCleanAsync(world.DataSource, IngestionWorld.Domain, batch, IngestionWorld.Person);
            return new Meeting(world, batch, item);
        }

        internal async Task AcceptAsync()
        {
            var closing = new BatchClosing(IngestionWorld.Domain, batch, CustodyAuthor.System) { Submitter = IngestionWorld.Person };
            Assert.Equal(BatchOutcome.Accepted, (await IngestionWorld.BatchesOf(world).AcceptAsync(closing, Token)).Outcome);
        }

        internal async Task GrantAsync()
        {
            var terms = new DomainGrantTerms(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)), "zqx-finalidade: os testes", "zqx-termo/1", "Anotação");
            Assert.Equal(DomainGrantOutcome.Granted, await new DomainGrantRegistry(owner).GrantAsync("zqx-nova", "zqx-domain-a", terms, Token));
        }

        /// <summary>Starts the two acts while the chain is held, so that both have begun before either is written, lets the chain go and answers what the person then has to annotate.</summary>
        internal async Task<IEnumerable<long>> MineAfterAsync(Func<Task> first, Func<Task> second)
        {
            Task[] acts;
            await using (var holding = await ContentTransaction.BeginAsync(world.DataSource, world.Actor, IngestionWorld.Domain, IsolationLevel.Serializable, Token))
            {
                await using var held = holding.CreateCommand(HeldEvent);
                _ = await held.ExecuteNonQueryAsync(Token);
                var earlier = first();
                await Contention.UntilSomeoneWaitsAsync(world);
                acts = [earlier, second()];
                await Contention.UntilSomeoneWaitsAsync(world, sessions: 2);
            }

            await Task.WhenAll(acts).WaitAsync(TimeSpan.FromSeconds(30), Token);
            await SeededAnnotations.VersionAsync(world.DataSource, IngestionWorld.Domain);
            await SeededCampaigns.CoverAsync(world.Database.AppConnectionString, IngestionWorld.Domain);
            var work = new WorkList(world.DataSource, TimeSpan.FromDays(7));
            var mine = await work.PageAsync(IngestionWorld.Domain, await world.PersonAsync("zqx-nova"), new WorkRequest(null, 1, 50), Token);
            return mine.Items.Select(item => item.ItemId);
        }

        public async ValueTask DisposeAsync()
        {
            await owner.DisposeAsync();
            await world.DisposeAsync();
        }
    }
}
