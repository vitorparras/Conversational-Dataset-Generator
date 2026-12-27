using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>The content world with a second person who annotates and one who arbitrates, and the assignments given by the curator.</summary>
internal sealed class AssignmentWorld : IAsyncDisposable
{
    internal static readonly TimeSpan DraftLifetime = TimeSpan.FromDays(7);

    private AssignmentWorld(ContentWorld content, (long First, long Second, long Arbiter, long Curator) people)
    {
        Content = content;
        (First, Second, Arbiter, Curator) = people;
        Assignments = new Assignments(content.DataSource);
        Work = new WorkList(content.DataSource, DraftLifetime);
    }

    internal ContentWorld Content { get; }

    internal Assignments Assignments { get; }

    internal WorkList Work { get; }

    internal long First { get; }

    internal long Second { get; }

    internal long Arbiter { get; }

    internal long Curator { get; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [SuppressMessage("Reliability", "CA2000", Justification = "The world goes to the one that is returned, which disposes it.")]
    internal static async Task<AssignmentWorld> CreateAsync()
    {
        var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync(
            ["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação'), ('zqx-arbitra', 'Arbitragem')", .. SeededGrants.FollowingTheRegistry]);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var people = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-anotadora-b"), await world.PersonAsync("zqx-arbitra"), await world.PersonAsync("zqx-curator"));
        return new AssignmentWorld(world, people);
    }

    /// <summary>An accepted item of the first domain, in the campaign open and assigned to nobody.</summary>
    internal async Task<long> ItemAsync()
    {
        var item = await Content.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), Token);
        await SeededCampaigns.CoverAsync(Content.Database.AppConnectionString, 1);
        return item;
    }

    /// <summary>An accepted material of the first domain in the form given, with so many items assigned to nobody, which the campaign open covers unless the test is about opening one.</summary>
    internal async Task<(long Batch, IReadOnlyList<long> Items)> MaterialAsync(string form, int count, bool covered = true)
    {
        await Content.Database.RunAsOwnerAsync(SeededBatches.StatementsOfForm(1, form));
        var batch = (long)(await Content.OwnerInDomainAsync(1, "SELECT max(id) FROM content.ingestion_batch"))!;
        var items = count == 0 ? [] : await ItemsAsync(batch, count);

        if (covered)
        {
            await SeededCampaigns.CoverAsync(Content.Database.AppConnectionString, 1);
        }

        return (batch, items);
    }

    // In one group: written one by one, hundreds of items cost seconds of transactions.
    private async Task<IReadOnlyList<long>> ItemsAsync(long batch, int count)
    {
        var texts = Enumerable.Range(0, count).Select(_ => ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"));
        var written = await Content.Writer.Inner.AddPseudonymizedItemsAsync(1, new NewItemGroup(batch, [.. texts]), Token);
        Assert.Empty(written.Taken);
        return written.ItemIds;
    }

    /// <summary>An accepted conversation of the first domain, of one item assigned to nobody.</summary>
    internal async Task<(long Batch, long Item)> ConversationAsync()
    {
        var (batch, items) = await MaterialAsync("conversation", 1);
        return (batch, items[0]);
    }

    /// <summary>Gives the item to the person, by the curator; zero when the person already has it.</summary>
    internal Task<long> AssignAsync(long item, long person) => SeededAssignments.GiveAsync(Content.DataSource, 1, Curator, person, item);

    /// <summary>Takes the item from the person, by the curator; zero when the person did not have it.</summary>
    internal Task<long> RemoveAsync(long item, long person) => SeededAssignments.TakeAsync(Content.DataSource, 1, Curator, person, item);

    /// <summary>The items the person still has to annotate, in order.</summary>
    internal async Task<string> MineAsync(long person) =>
        string.Join(',', (await Work.PageAsync(1, person, new WorkRequest(null, 1, 50), Token)).Items.Select(item => item.ItemId.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The events of the assignment the chain holds, in order: what they are about, the step, the reason, the person assigned and who acted.</summary>
    internal Task<IReadOnlyList<string>> EventsAsync() => Content.Database.FirstColumnAsOwnerAsync(
        "SELECT concat_ws('|', item_kind, item_id, step, reason, reference, coalesce(actor_person_id::text, 'system')) FROM public.custody_event WHERE step LIKE 'assignment%' "
        + "ORDER BY sequence");

    /// <summary>The first value of the first row of the statement, as the application, under the domain and in the name of the actor, after the other statement given.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the tests.")]
    internal async Task<object?> AsAsync(ContentActor actor, string statement, string? before = null)
    {
        await using var transaction = await ContentTransaction.BeginAsync(Content.DataSource, actor, 1, Token);
        if (before is not null)
        {
            await using var first = transaction.CreateCommand(before);
            _ = await first.ExecuteNonQueryAsync(Token);
        }

        await using var command = transaction.CreateCommand(statement);
        var value = await command.ExecuteScalarAsync(Token);
        await transaction.CommitAsync(Token);
        return value;
    }

    /// <summary>
    /// Starts the writing while the curator has taken the item from the person and not committed it yet, commits once the writing waits for it, and answers what the writing answered.
    /// </summary>
    internal async Task<T> WhileRemovedAsync<T>(long item, long person, Func<Task<T>> write)
    {
        await using var removing = await ContentTransaction.BeginAsync(Content.DataSource, ContentActor.Person(Curator), 1, Token);
        await using var removal = removing.CreateCommand(
            "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason, reference) "
            + "VALUES (@curator, 'item_text', @item, 'assignment_removed', 'administrative_act', 'pessoa/' || @person); "
            + "UPDATE content.assignment SET removed_by = @curator WHERE item_id = @item AND person_id = @person");
        _ = removal.Parameters.AddWithValue("curator", Curator);
        _ = removal.Parameters.AddWithValue("item", item);
        _ = removal.Parameters.AddWithValue("person", person);
        _ = await removal.ExecuteNonQueryAsync(Token);
        var writing = write();
        await Contention.UntilSomeoneWaitsAsync(Content, writing: writing);
        await removing.CommitAsync(Token);
        return await writing.WaitAsync(TimeSpan.FromSeconds(30), Token);
    }

    /// <summary>The state and the constraint of the refusal of the statement by the database.</summary>
    internal async Task<string> RefusalAsync(ContentActor actor, string statement, string? before = null)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => AsAsync(actor, statement, before));
        return $"{refused.SqlState}:{refused.ConstraintName}";
    }

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
