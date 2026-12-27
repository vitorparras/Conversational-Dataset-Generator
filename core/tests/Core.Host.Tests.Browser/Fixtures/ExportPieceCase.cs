using System.Diagnostics.CodeAnalysis;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Host.Tests.Releasing;
using Core.Persistence.Content.Exporting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The screens of the request to export over selections given by the rule of production: each state at an address of the test, and the form and the list at their own, where what is sent is judged as
/// the server judges it and kept nowhere.
/// </summary>
internal static class ExportPieceCase
{
    /// <summary>The list with two requests, beside the states of the form.</summary>
    internal const string List = "lista";

    /// <summary>Every state of the two screens, by the name of its address.</summary>
    internal static IEnumerable<string> Slugs => [.. ReleaseCase.States.Keys, List];

    internal static ScreenParts Parts() => new() { Screens = Map };

    internal static string AddressOf(string slug) => $"/zqx-exportacao-6260/{slug}";

    private static void Map(IEndpointRouteBuilder routes)
    {
        foreach (var (slug, state) in ReleaseCase.States)
        {
            _ = routes.MapGet(AddressOf(slug), (HttpContext context) => Form(context, state.View, state.Asked)).WithMetadata(ScreenAccess.Everyone);
        }

        _ = routes.MapGet(AddressOf(List), (HttpContext context) => Listed(context, sent: false)).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(ScreenPaths.Releases, (HttpContext context) => Listed(context, context.Request.Query.ContainsKey(ReleaseListScreen.SentKey))).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(ScreenPaths.ReleaseNew, (HttpContext context) => Form(context, ReleaseCase.View(ReleaseCase.Standing), asked: null)).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapPost(ScreenPaths.ReleaseNew, async (HttpContext context) =>
        {
            var asked = ReleaseAsked.Of(await context.Request.ReadFormAsync(context.RequestAborted));
            var view = ReleaseCase.View(ReleaseCase.Standing, asked.Condition, asked.LeavesOut);
            return view.Takes(asked) ? Results.Redirect($"{ScreenPaths.Releases}?{ReleaseListScreen.SentKey}") : Form(context, view, asked);
        }).WithMetadata(ScreenAccess.Everyone);
    }

    private static IResult Form(HttpContext context, ReleaseView? view, ReleaseAsked? asked) => ScreenResult.Of(
        context,
        typeof(ReleaseRequestScreen),
        ReleaseRequestScreen.Title,
        new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(ReleaseRequestScreen.View)] = view, [nameof(ReleaseRequestScreen.Asked)] = asked });

    private static IResult Listed(HttpContext context, bool sent)
    {
        var day = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        return ScreenResult.Of(context, typeof(ReleaseListScreen), ReleaseListScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseListScreen.Found)] = new ExportPage([new ListedExport(13, 1240, day), new ListedExport(12, 5, day.AddDays(-1))], 2),
            [nameof(ReleaseListScreen.Sent)] = sent
        });
    }
}

/// <summary>The host of the screens of the request to export, started once for the tests of a class and discarded with it.</summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class ExportHostFixture : IAsyncLifetime
{
    private ScreenHost? host;

    internal ScreenHost Host => host ?? throw new InvalidOperationException("The host of the export was not started.");

    public async ValueTask InitializeAsync() => host = await ScreenHost.StartAsync(ExportPieceCase.Parts(), CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        if (host is not null)
        {
            await host.DisposeAsync();
        }
    }
}
