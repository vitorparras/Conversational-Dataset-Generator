using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.People;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen of the events of access: the chain read as a series of readings, refusals, reversals revealed and grants, filtered by person, domain and period, with the filter and the page
/// in the address and both cut by the server. Only the function of audit reaches it; who has any other gets the answer of a route that does not exist.
/// </summary>
internal static class EventsScreensEndpoint
{
    /// <summary>The place in the menu, before the server's log.</summary>
    private const int Place = 91;

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(ScreenPaths.Events, ShowAsync).WithMetadata(ScreenAccess.Of(EventsScreen.Title, Place, PersonFunctions.Audit));

    /// <summary>A page of the events the filter keeps, the newest first; a refused day is said at its field and lists nothing.</summary>
    private static async Task<IResult> ShowAsync(HttpContext context, [FromServices] AccessSeries? series, [FromServices] DomainListing? listing, [FromServices] TimeProvider? clock)
    {
        if (series is null || listing is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var query = context.Request.Query;
        var today = DateOnly.FromDateTime((clock ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        var person = query[EventsScreen.PersonKey].ToString().Trim();
        var domain = query[EventsScreen.DomainKey].ToString();
        var refusals = query[EventsScreen.RefusalsKey] == EventsScreen.Yes;
        var from = Typed(query[EventsScreen.FromKey], today.AddDays(-EventsScreen.DefaultDays + 1));
        var until = Typed(query[EventsScreen.UntilKey], today);
        var page = Math.Clamp(int.TryParse(query[EventsScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var asked) ? asked : 1, 1, EventsScreen.LastPage);
        var domains = (await listing.ListAsync(context.RequestAborted)).Select(listed => listed.Name).ToArray();
        var known = domains.Contains(domain, StringComparer.Ordinal);
        var (start, end, problem) = EventsScreen.IntervalOf(from, until);
        var filter = new AccessFilter(start, end)
        {
            Person = person.Length == 0 ? null : person,
            Domain = known ? domain : null,
            RefusalsOnly = refusals,
            Skip = (page - 1) * EventsScreen.Size,
            Take = EventsScreen.Size + 1,
        };
        var rows = problem == EventsScreen.Problem.None ? await series.PageAsync(filter, context.RequestAborted) : [];
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(EventsScreen.Person)] = person,
            [nameof(EventsScreen.Domain)] = known ? domain : string.Empty,
            [nameof(EventsScreen.Domains)] = domains,
            [nameof(EventsScreen.From)] = from,
            [nameof(EventsScreen.Until)] = until,
            [nameof(EventsScreen.Refusals)] = refusals,
            [nameof(EventsScreen.Error)] = problem,
            [nameof(EventsScreen.Rows)] = rows.Take(EventsScreen.Size).ToArray(),
            [nameof(EventsScreen.Page)] = page,
            [nameof(EventsScreen.HasNext)] = rows.Count > EventsScreen.Size,
        };
        return ScreenResult.Of(context, typeof(EventsScreen), EventsScreen.Title, screen);
    }

    /// <summary>The day the address carries, or the one given when it carries none.</summary>
    private static string Typed(string? typed, DateOnly otherwise) => string.IsNullOrEmpty(typed) ? otherwise.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : typed;
}
