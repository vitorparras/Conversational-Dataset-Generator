using System.Globalization;
using System.Net;
using Core.Host.Endpoints;
using Core.Host.Tests.Submissions;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Tests.Releasing;

/// <summary>What the tests of the decision over a database send, and what they count afterwards.</summary>
internal static class ExportDecisionRoutes
{
    internal const string Decided = "SELECT COALESCE(string_agg(request_id || ':' || outcome, ',' ORDER BY request_id), '') FROM content.export_decision";
    internal const string Opened = "SELECT count(*)::text FROM public.custody_event WHERE step = 'export_request_read'";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static string PageOf(long request) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseDecision, request);

    internal static string ApproveOf(long request) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseApprove, request);

    internal static string RefuseOf(long request) => ScreenPaths.ReleaseOf(ScreenPaths.ReleaseRefuse, request);

    /// <summary>The curator of the first domain asks for the export, and its check ends as given.</summary>
    internal static async Task<long> AskedAsync(ReleaseWorld world, ExportCheckOutcome? check = ExportCheckOutcome.Clear)
    {
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, await ExportRouteTests.FormAsync(world)));
        var request = long.Parse(await world.Inner.ScalarAsync("SELECT max(id)::text FROM content.export_request"), CultureInfo.InvariantCulture);
        if (check is { } ended)
        {
            await CloseAsync(world, request, new ExportCheck(ended));
        }

        return request;
    }

    internal static Task CloseAsync(ReleaseWorld world, long request, ExportCheck check) =>
        ExportChecks.CloseAsync(world.Inner.Submissions.DataSource, SubmissionWorld.Domain, request, check, Token);

    internal static Task<Reply> SendAsync(ReleaseWorld world, string route, long person, string reason = "") =>
        world.AnswerAsync(HttpMethod.Post, route, person, new Dictionary<string, string> { [ReleaseDecisionEndpoint.ReasonField] = reason });

    /// <summary>Neither who receives nor the contract is in a line of the log, nor in what is given.</summary>
    internal static void AssertUntold(ReleaseWorld world, params string[] given)
    {
        Assert.NotEmpty(world.Logged);
        Assert.All([.. world.Logged, .. given], text => Assert.All([ReleaseCase.Recipient, ReleaseCase.Contract], typed => Assert.DoesNotContain(typed, text, StringComparison.Ordinal)));
    }
}
