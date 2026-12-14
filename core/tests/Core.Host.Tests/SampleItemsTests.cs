using Core.Host.Review;
using Core.Host.Tests.Submissions;
using Core.Persistence.Ingestion;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests;

/// <summary>
/// The items of the open sample when the grant of the reviewer ends between the reading of the batch and the reading of its texts (#1296): no text is opened, nothing is recorded,
/// and the screen is told it was for want of a grant, which it says to the reviewer.
/// </summary>
[Trait("Category", "Database")]
public sealed class SampleItemsTests
{
    [DatabaseFact]
    public async Task AGrantRevokedAfterTheBatchWasReadOpensNoTextAndSaysWhy()
    {
        await using var world = await SampleReviewWorld.StartAsync();
        await world.DrawAndReviewAsync(reviewed: 0);
        var held = (await world.StateAsync())!;
        await world.Submissions.Database.RunAsOwnerAsync($"UPDATE public.domain_grant SET revoked_at = now() WHERE person_id = {world.Curator}");

        var (items, withoutGrant) = await SampleItems.OpenAsync(
            new SampleTextReader(world.Submissions.DataSource, world.Submissions.Content), world.Batch, SubmissionWorld.Domain, world.Curator, held, TestContext.Current.CancellationToken);

        Assert.Equal((true, true), (items is null, withoutGrant));
        Assert.DoesNotContain(await world.StepsAsync("item_text"), step => step.Contains("text_read", StringComparison.Ordinal));
    }
}
