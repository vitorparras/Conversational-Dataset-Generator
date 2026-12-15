using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// Who the policy of the assignments takes for the system: only an actor declared as <c>system:</c> and the name of a work. Each case runs with the domain open to every actor, so that
/// only this policy is left to hide the assignment.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignmentActorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OnlyAnActorDeclaredAsAWorkOfTheSystemSeesTheAssignmentsOfEveryone()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        _ = await world.AssignAsync(await world.ItemAsync(), world.Second);
        await world.Content.Database.RunAsOwnerAsync("CREATE POLICY wider ON content.assignment FOR SELECT USING (true)");

        var seen = new List<string>();
        foreach (var actor in (string?[])[null, string.Empty, "zqx", "system", "system:", "System:copy", "person:", "person:0", "person:zqx", " system:copy", "system:copy"])
        {
            seen.Add($"{actor ?? "none"}={await SeenAsync(world, actor)}");
        }

        Assert.Equal(
            ["none=0", "=0", "zqx=0", "system=0", "system:=0", "System:copy=0", "person:=0", "person:0=0", "person:zqx=0", " system:copy=0", "system:copy=1"], seen);
    }

    // A transaction of the application that declares the actor as given, by hand, or none at all.
    private static async Task<long> SeenAsync(AssignmentWorld world, string? actor)
    {
        await using var connection = await Sql.OpenAsync(world.Content.Database.AppConnectionString);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        if (actor is not null)
        {
            await using var declaring = new NpgsqlCommand("SELECT pg_catalog.set_config('app.actor', @actor, true)", connection, transaction);
            _ = declaring.Parameters.AddWithValue("actor", actor);
            _ = await declaring.ExecuteScalarAsync(Token);
        }

        await using var counting = new NpgsqlCommand("SELECT count(*) FROM content.assignment", connection, transaction);
        return (long)(await counting.ExecuteScalarAsync(Token))!;
    }
}
