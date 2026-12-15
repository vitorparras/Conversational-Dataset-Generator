using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>The content world with a second person who annotates and one who arbitrates, and the assignments asked for by the curator.</summary>
internal sealed class AssignmentWorld : IAsyncDisposable
{
    internal static readonly TimeSpan DraftLifetime = TimeSpan.FromDays(7);

    private AssignmentWorld(ContentWorld content, (long First, long Second, long Arbiter, long Curator) people)
    {
        Content = content;
        (First, Second, Arbiter, Curator) = people;
        Assignments = new Assignments(content.DataSource, TimeProvider.System);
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

    internal static async Task<AssignmentWorld> CreateAsync()
    {
        var world = await ContentWorld.CreateAsync();
        await world.Database.RunAsOwnerAsync(
            ["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação'), ('zqx-arbitra', 'Arbitragem')", .. SeededGrants.FollowingTheRegistry]);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var people = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-anotadora-b"), await world.PersonAsync("zqx-arbitra"), await world.PersonAsync("zqx-curator"));
        return new AssignmentWorld(world, people);
    }

    /// <summary>An accepted item of the first domain, assigned to nobody.</summary>
    internal Task<long> ItemAsync() =>
        Content.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), Token);

    internal Task<AssignmentResult> AssignAsync(long item, long person) => Assignments.AssignAsync(new AssignmentRequest(1, item, person, Curator), Token);

    internal Task<AssignmentResult> RemoveAsync(long item, long person) => Assignments.RemoveAsync(new AssignmentRequest(1, item, person, Curator), Token);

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

    /// <summary>The state and the constraint of the refusal of the statement by the database.</summary>
    internal async Task<string> RefusalAsync(ContentActor actor, string statement, string? before = null)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => AsAsync(actor, statement, before));
        return $"{refused.SqlState}:{refused.ConstraintName}";
    }

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
