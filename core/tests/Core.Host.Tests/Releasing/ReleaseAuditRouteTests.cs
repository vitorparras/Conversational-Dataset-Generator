using System.Globalization;
using System.Net;
using AngleSharp.Html.Parser;
using Core.Host.Endpoints;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Releasing.ExportDecisionRoutes;

namespace Core.Host.Tests.Releasing;

/// <summary>What the audit reaches of an export behind the real gate: the acts of the chain, with who did them, and never who receives it.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseAuditRouteTests
{
    [DatabaseFact]
    public async Task AuditSeesNoRecipient()
    {
        await using var world = await ReleaseWorld.StartAsync();
        var request = await AskedAsync(world);
        ReleaseWorld.AssertStatus(HttpStatusCode.OK, await world.AnswerAsync(HttpMethod.Get, PageOf(request), world.Inner.Second));
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await SendAsync(world, ApproveOf(request), world.Inner.Second));
        await world.Inner.Submissions.Database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('zqx-auditora', '{PersonFunctions.Audit}')");
        var auditor = long.Parse(await world.Inner.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-auditora'"), CultureInfo.InvariantCulture);

        var events = await world.AnswerAsync(HttpMethod.Get, ScreenPaths.Events, auditor);

        ReleaseWorld.AssertStatus(HttpStatusCode.OK, events);
        var told = (await new HtmlParser().ParseDocumentAsync(events.Page, TestContext.Current.CancellationToken)).QuerySelectorAll("tbody tr").Select(row => row.TextContent).ToList();
        Assert.All(
            ["Fez o", "Leu quem recebe e o contrato do", "Aprovou o"],
            act => Assert.Contains(told, line => line.Contains($"{act} pedido de exportação {request}", StringComparison.Ordinal)));
        AssertUntold(world, events.Page);
        foreach (var route in new[] { ScreenPaths.Releases, PageOf(request), ScreenPaths.ReleaseOf(ScreenPaths.ReleaseHistory, request) })
        {
            ReleaseWorld.AssertStatus(HttpStatusCode.NotFound, await world.AnswerAsync(HttpMethod.Get, route, auditor));
        }
    }
}
