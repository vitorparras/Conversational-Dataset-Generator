using System.Net;
using Core.Boundary.Fake;
using Core.Host.Screens;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The collision over the form of the submission, from the post to the page (#1172): a writing the database never serializes is answered 503 with the page that says to send again, and
/// no item is kept.
/// </summary>
[Trait("Category", "Database")]
public sealed class SubmissionCollidedRouteTests
{
    [DatabaseFact]
    public async Task ASendingWhoseMarkersTheDatabaseNeverSerializesIsAnswered503WithThePageThatSaysToSendAgain()
    {
        await using var world = await SubmissionScreensRouteTests.World.StartAsync(recognizer: new FakeRecognizer());
        await world.Inner.Database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_markers_conflict() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
            + "BEGIN RAISE EXCEPTION 'conflict' USING ERRCODE = '40001'; END $f$; "
            + "CREATE TRIGGER zqx_markers_conflict BEFORE INSERT ON content.marker_in_use FOR EACH ROW EXECUTE FUNCTION public.zqx_markers_conflict()");

        var (status, _, page) = await world.PostAsync(
            SubmissionScreensRouteTests.Fields(), content: SubmissionWorld.Messages(("ZQXANA", "ZQX-FAKE-PERSON-1 viu"), ("ZQXBETO", "e saiu")));

        Assert.Equal((HttpStatusCode.ServiceUnavailable, 0L), (status, await world.Inner.ItemRowsAsync()));
        Assert.Contains(SubmissionTexts.Collided, page, StringComparison.Ordinal);
    }
}
