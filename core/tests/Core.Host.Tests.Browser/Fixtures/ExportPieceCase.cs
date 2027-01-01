using System.Diagnostics.CodeAnalysis;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Host.Tests.Releasing;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The screens of the request to export over selections given by the rule of production: each state at an address of the test, and the form and the list at their own, where what is sent is judged as
/// the server judges it and kept nowhere.
/// </summary>
internal static class ExportPieceCase
{
    /// <summary>The list with two requests, beside the states of the form.</summary>
    internal const string List = "lista";

    /// <summary>The form given back to a session that asked too soon.</summary>
    internal const string Soon = "pedir-cedo";

    /// <summary>The list with its filter in use, and with a period that cannot be, by what each asks for.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Filtered = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["lista-filtro"] = $"?{ReleaseFilter.FromKey}=2026-12-01&{ReleaseFilter.UntilKey}=2026-12-31&{ReleaseFilter.StandingKey}={ReleaseFilter.Delivered}&{ReleaseFilter.MarkKey}={ReleaseCase.Mark}",
        ["lista-data-errada"] = $"?{ReleaseFilter.FromKey}=2026-12-31&{ReleaseFilter.UntilKey}=2026-12-01"
    };

    /// <summary>The history of an export delivered, and the same when who receives it was not opened.</summary>
    internal static readonly IReadOnlyDictionary<string, ExportParties> Histories = new Dictionary<string, ExportParties>(StringComparer.Ordinal)
    {
        ["historico"] = ReleaseCase.Opened,
        ["historico-sem-registro"] = new ExportParties(ContentReadOutcome.NotRecorded)
    };

    /// <summary>The confirmations: of an approval, and of a refusal sent without a reason.</summary>
    internal const string Approve = "confirmar-aprovacao";
    internal const string Refuse = "confirmar-recusa";

    /// <summary>The release of one finding, sent without a reason.</summary>
    internal const string Finding = "liberar-trecho";

    /// <summary>Every state of the screens, by the name of its address.</summary>
    internal static IEnumerable<string> Slugs => [.. ReleaseCase.States.Keys, Soon, List, .. Filtered.Keys, .. Histories.Keys, .. ReleaseCase.Decisions.Keys, Approve, Refuse, Finding, .. ReleaseCase.Productions.Keys, .. ReleaseCase.Deliveries.Keys];

    internal static ScreenParts Parts() => new() { Screens = Map };

    internal static string AddressOf(string slug) => $"/zqx-exportacao-6260/{slug}";

    private static void Map(IEndpointRouteBuilder routes)
    {
        foreach (var (slug, state) in ReleaseCase.States)
        {
            _ = routes.MapGet(AddressOf(slug), (HttpContext context) => Form(context, state.View, state.Asked)).WithMetadata(ScreenAccess.Everyone);
        }

        _ = routes.MapGet(AddressOf(Soon), (HttpContext context) => Form(context, ReleaseCase.View(ReleaseCase.Standing), ReleaseCase.Typed, wait: 42)).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(AddressOf(List), (HttpContext context) => Listed(context, sent: false)).WithMetadata(ScreenAccess.Everyone);
        foreach (var (slug, asked) in Filtered)
        {
            _ = routes.MapGet(AddressOf(slug), (HttpContext context) => Listed(context, sent: false, new QueryCollection(QueryHelpers.ParseQuery(asked)))).WithMetadata(ScreenAccess.Everyone);
        }

        foreach (var (slug, parties) in Histories)
        {
            _ = routes.MapGet(AddressOf(slug), (HttpContext context) => ScreenResult.Of(
                context, typeof(ReleaseHistoryScreen), ReleaseHistoryScreen.TitleOf(ReleaseCase.Told.Id), new Dictionary<string, object?>(ReleaseCase.History(ReleaseCase.Told, parties), StringComparer.Ordinal)))
                .WithMetadata(ScreenAccess.Everyone);
        }

        foreach (var (slug, given) in ReleaseCase.Decisions)
        {
            _ = routes.MapGet(AddressOf(slug), (HttpContext context) => Decision(context, given)).WithMetadata(ScreenAccess.Everyone);
        }

        foreach (var (slug, given) in ReleaseCase.Productions)
        {
            _ = routes.MapGet(AddressOf(slug), (HttpContext context) => Production(context, given)).WithMetadata(ScreenAccess.Everyone);
        }

        foreach (var (slug, given) in ReleaseCase.Deliveries)
        {
            _ = routes.MapGet(AddressOf(slug), (HttpContext context) => Delivery(context, given)).WithMetadata(ScreenAccess.Everyone);
        }

        _ = routes.MapPost(ScreenPaths.ReleaseRetrieve, () => Results.Bytes("zqx"u8.ToArray(), "application/zip", "exportacao-12.zip")).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(AddressOf(Approve), (HttpContext context) => Confirmation(context, ReleaseCase.Stopped, ReleaseCase.Opened)).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(AddressOf(Refuse), (HttpContext context) => Confirmation(context, ReleaseCase.Asked, parties: null)).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(AddressOf(Finding), Release).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(ScreenPaths.ReleaseDecision, (HttpContext context) => Decision(context, ReleaseCase.Decisions[context.Request.Query.ContainsKey(ReleaseDecisionEndpoint.Decided) ? "aprovado" : "decidir"]))
            .WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(ScreenPaths.ReleaseApprove, (HttpContext context) => Confirmation(context, ReleaseCase.Asked, ReleaseCase.Opened)).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapPost(ScreenPaths.ReleaseApprove, (long id) => Results.Redirect($"{ScreenPaths.ReleaseOf(ScreenPaths.ReleaseDecision, id)}?{ReleaseDecisionEndpoint.Decided}")).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(ScreenPaths.Releases, (HttpContext context) => Listed(context, context.Request.Query.ContainsKey(ReleaseListScreen.SentKey))).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapGet(ScreenPaths.ReleaseNew, (HttpContext context) => Form(context, ReleaseCase.View(ReleaseCase.Standing), asked: null)).WithMetadata(ScreenAccess.Everyone);
        _ = routes.MapPost(ScreenPaths.ReleaseNew, async (HttpContext context) =>
        {
            var asked = ReleaseAsked.Of(await context.Request.ReadFormAsync(context.RequestAborted));
            var view = ReleaseCase.View(ReleaseCase.Standing, asked.Condition, asked.LeavesOut);
            return view.Takes(asked) ? Results.Redirect($"{ScreenPaths.Releases}?{ReleaseListScreen.SentKey}") : Form(context, view, asked);
        }).WithMetadata(ScreenAccess.Everyone);
    }

    private static RazorComponentResult<ScreenFrame> Form(HttpContext context, ReleaseView? view, ReleaseAsked? asked, int? wait = null) => ScreenResult.Of(
        context,
        typeof(ReleaseRequestScreen),
        ReleaseRequestScreen.Title,
        new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(ReleaseRequestScreen.View)] = view, [nameof(ReleaseRequestScreen.Asked)] = asked, [nameof(ReleaseRequestScreen.Wait)] = wait });

    private static RazorComponentResult<ScreenFrame> Decision(HttpContext context, IDictionary<string, object?> given) =>
        ScreenResult.Of(context, typeof(ReleaseDecisionScreen), ReleaseDecisionScreen.TitleOf(ReleaseCase.Asked, isToDecide: true), new Dictionary<string, object?>(given, StringComparer.Ordinal));

    private static RazorComponentResult<ScreenFrame> Production(HttpContext context, IDictionary<string, object?> given) =>
        ScreenResult.Of(context, typeof(ReleaseProductionScreen), ReleaseProductionScreen.TitleOf(ReleaseCase.Approved.Id), new Dictionary<string, object?>(given, StringComparer.Ordinal));

    private static RazorComponentResult<ScreenFrame> Delivery(HttpContext context, IDictionary<string, object?> given) =>
        ScreenResult.Of(context, typeof(ReleaseDeliveryScreen), ReleaseDeliveryScreen.TitleOf(ReleaseCase.Approved.Id), new Dictionary<string, object?>(given, StringComparer.Ordinal));

    private static RazorComponentResult<ScreenFrame> Confirmation(HttpContext context, AskedExport request, ExportParties? parties) => ScreenResult.Of(
        context,
        typeof(ReleaseConfirmScreen),
        ReleaseConfirmScreen.TitleOf(request.Id, refuses: parties is null),
        new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseConfirmScreen.Request)] = request,
            [nameof(ReleaseConfirmScreen.Parties)] = parties,
            [nameof(ReleaseConfirmScreen.IsMissing)] = parties is null
        });

    private static RazorComponentResult<ScreenFrame> Release(HttpContext context) => ScreenResult.Of(
        context,
        typeof(ReleaseFindingScreen),
        ReleaseFindingScreen.Title,
        new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReleaseFindingScreen.Request)] = ReleaseCase.Approved.Id,
            [nameof(ReleaseFindingScreen.Finding)] = ReleaseCase.InItem,
            [nameof(ReleaseFindingScreen.Stretch)] = new ReleaseStretch("000.000.000-01"),
            [nameof(ReleaseFindingScreen.IsMissing)] = true
        });

    // The person reads their own requests, one of them changed since, and the ones of others, one of which waits for them.
    private static RazorComponentResult<ScreenFrame> Listed(HttpContext context, bool sent, IQueryCollection? asked = null)
    {
        var own = ReleaseCase.Refused with { Id = 13, RequestedBy = 9 };
        var changed = ReleaseCase.Asked with { Id = 14, RequestedBy = 9, Check = ExportCheckOutcome.Changed };
        var filter = ReleaseFilter.Of(asked ?? context.Request.Query);
        AskedExport[] kept = [changed, own, ReleaseCase.Stopped, ReleaseCase.Approved with { Id = 11 }, ReleaseCase.Delivered with { Id = 10 }];
        kept = filter.Kept.Mark is { } mark ? [.. kept.Where(request => request.Handover?.Mark == mark)] : kept;
        var found = new ExportPage(kept, kept.Length);
        var given = ReleaseCase.Listing(found, new ExportPage([ReleaseCase.Stopped], 21), now: ReleaseCase.View(ReleaseCase.Unmended));
        return ScreenResult.Of(context, typeof(ReleaseListScreen), ReleaseListScreen.Title, new Dictionary<string, object?>(given, StringComparer.Ordinal)
        {
            [nameof(ReleaseListScreen.Filter)] = filter,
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
