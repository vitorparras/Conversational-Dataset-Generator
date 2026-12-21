using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>The copy carries the assignments of every person, and the load of the restore puts them back as the copy has them, the removed ones still removed.</summary>
[Trait("Category", "Database")]
public sealed class RestoredAssignmentsTests
{
    private const string Rows =
        "SELECT pg_catalog.string_agg(pg_catalog.concat_ws(':', person_id, item_id, made_at, removed_at, campaign_id, position, passage, seed), ',' ORDER BY id) FROM content.assignment";

    [DatabaseFact]
    public async Task CopyAndRestoreCarryAssignments()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: AssignedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var source = (string?)await FidelityWorld.InSystemScopeAsync(copied.World.DataSource, 1, Rows);
        var lines = await File.ReadAllLinesAsync(Path.Combine(copied.Folder, "content.assignment.jsonl"), TestContext.Current.CancellationToken);
        Assert.Equal(2, lines.Length);
        Assert.NotNull(source);
        Assert.Equal(source, (string?)await FidelityWorld.InSystemScopeAsync(restored.App, 1, Rows));
    }

    // One assignment removed and one in force, of the one person who annotates in the world, who asks for both and whose grant ends before the copy.
    private static async Task AssignedAsync(FidelityWorld world)
    {
        var token = TestContext.Current.CancellationToken;
        await world.RunAsOwnerAsync([.. SeededGrants.FollowingTheRegistry]);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var assignments = new Assignments(world.DataSource, TimeProvider.System);
        foreach (var text in new[] { "um", "dois" })
        {
            var item = await world.Writer.AddPseudonymizedItemAsync(
                1, ItemTexts.PseudonymizedItem($"texto bruto {text} zqx", $"texto sanitizado {text} zqx", $"texto pseudonimizado {text} zqx"), token);
            await SeededCampaigns.CoverAsync(world.DataSource.ConnectionString, 1);
            var request = new AssignmentRequest(1, item, PersonId: 1, ById: 1);
            Assert.Equal(AssignmentOutcome.Assigned, (await assignments.AssignAsync(request, token)).Outcome);
            if (string.Equals(text, "um", StringComparison.Ordinal))
            {
                Assert.Equal(AssignmentOutcome.Removed, (await assignments.RemoveAsync(request, token)).Outcome);
            }
        }

        await world.RunAsOwnerAsync("UPDATE public.domain_grant SET revoked_at = now() WHERE revoked_at IS NULL");
    }
}
