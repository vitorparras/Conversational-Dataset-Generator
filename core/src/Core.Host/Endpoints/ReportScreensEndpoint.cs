using System.Globalization;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reporting;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Core.Host.Endpoints;

/// <summary>
/// The queue of the reports of personal data, for the curation of the domain of work: the list with the state and the page in the address, the detail that reads nothing until the text
/// is asked, and the rejection, confirmed on a page of its own, as the confirmation is in <see cref="ReportConfirmationEndpoint"/>. A report of another domain answers as an address that does not exist.
/// </summary>
internal static class ReportScreensEndpoint
{
    private const int Place = 31;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.Reports, ListAsync).WithMetadata(ScreenAccess.OfFunction(ReportsScreen.MenuCaption, Place, PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.Report, DetailAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.Report, OpenAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
        _ = endpoints.MapGet(ScreenPaths.ReportRejection, ConfirmAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.ReportRejection, RejectAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
        ReportConfirmationEndpoint.Map(endpoints);
    }

    private static async Task<IResult> ListAsync(HttpContext context, [FromServices] PersonalDataReports? reports, [FromServices] ItemDesk? desk)
    {
        if (reports is null || desk is null)
        {
            return ScreenResult.Unavailable(context);
        }

        var query = context.Request.Query;
        var state = ReportsScreen.StateOf(query[ReportsScreen.StateKey]);
        var page = int.TryParse(query[ReportsScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var asked) ? Math.Clamp(asked, 1, ReportsScreen.LastPage) : 1;
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReportsScreen.State)] = state,
            [nameof(ReportsScreen.Page)] = page,
            [nameof(ReportsScreen.Rejected)] = query.ContainsKey(ReportsScreen.RejectedMark),
            [nameof(ReportsScreen.Confirmed)] = query.ContainsKey(ReportsScreen.ConfirmedMark),
            [nameof(ReportsScreen.Reported)] = query.ContainsKey(ReportsScreen.ReportedMark),
        };
        if (await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync) is { } domain)
        {
            var reader = ContentActor.Person(RequestReader.ReaderOf(context));
            var asking = new ReportPage(state, ReportsScreen.Size + 1, (page - 1) * ReportsScreen.Size);
            var rows = await reports.PageAsync(reader, domain.Id, asking, context.RequestAborted);
            screen[nameof(ReportsScreen.Counts)] = await reports.CountAsync(reader, domain.Id, context.RequestAborted);
            screen[nameof(ReportsScreen.Rows)] = rows.Take(ReportsScreen.Size).ToList();
            screen[nameof(ReportsScreen.HasNext)] = rows.Count > ReportsScreen.Size;
            screen[nameof(ReportsScreen.Motives)] = state == ReportState.Confirmed ? await reports.CountConfirmedAsync(reader, domain.Id, context.RequestAborted) : null;
        }

        return ScreenResult.Of(context, typeof(ReportsScreen), ReportsScreen.Title, screen);
    }

    // The facts only: an address never opens the text, so that a page opened again records no reading nobody asked for.
    private static async Task<IResult> DetailAsync(long id, HttpContext context, [FromServices] PersonalDataReports? reports, [FromServices] ItemDesk? desk)
    {
        var (found, answer) = await FoundAsync(id, context, reports, desk);
        return found is null ? answer! : Shown(context, found);
    }

    // A post whose page saw fewer readings than the chain holds was sent again: it answers 409 with the facts and the button, and reads nothing.
    private static async Task<IResult> OpenAsync(long id, HttpContext context, [FromServices] PersonalDataReports? reports, [FromServices] ItemDesk? desk)
    {
        var (found, answer) = await FoundAsync(id, context, reports, desk);
        if (found is null || found.Facts.Emptied is not null)
        {
            return answer ?? Shown(context, found!);
        }

        var form = await RequestReader.FormAsync(context);
        var seen = long.TryParse(form?[ItemScreen.SeenKey], NumberStyles.None, CultureInfo.InvariantCulture, out var counted) ? counted : -1;
        if (!found.Facts.WithoutGrant && seen != found.Facts.Readings)
        {
            return Shown(context, found with { Repeated = true });
        }

        var read = await found.Desk.TextAsync(found.Reader, found.Domain, found.Report.ItemId, seen, context.RequestAborted);
        switch (read?.Outcome)
        {
            case null:
                return ScreenResult.Unavailable(context);
            case ContentReadOutcome.WithoutGrant:
                return ScreenResult.WithoutGrant(context);
            case ContentReadOutcome.Repeated:
                // Another opening of the same page recorded its reading after the count above; the count is taken again, so that the button reads once more.
                var (again, gone) = await FoundAsync(id, context, reports, desk);
                return again is null ? gone! : Shown(context, again with { Repeated = true });
            default:
                // The report again after the text: it says whether the text read is still the one the span was marked on.
                return await found.Reports.FindAsync(ContentActor.Person(found.Reader), found.Domain, id, context.RequestAborted) is { } report
                    ? Shown(context, found with { Report = report, Read = read })
                    : ScreenResult.NotFound(context);
        }
    }

    private static async Task<IResult> ConfirmAsync(long id, HttpContext context, [FromServices] PersonalDataReports? reports, [FromServices] ItemDesk? desk)
    {
        var (found, answer) = await FoundAsync(id, context, reports, desk);
        return found switch
        {
            null => answer!,
            { IsOwn: true } => Shown(context, found with { Refused = true }),
            { Report.State: ReportState.Open } => Asked(context, found.Report, notRecorded: false),
            _ => Shown(context, found with { Decided = true }),
        };
    }

    private static async Task<IResult> RejectAsync(long id, HttpContext context, [FromServices] PersonalDataReports? reports, [FromServices] ItemDesk? desk)
    {
        var (found, answer) = await FoundAsync(id, context, reports, desk);
        if (found is null)
        {
            return answer!;
        }

        switch (await found.Reports.RejectAsync(found.Reader, found.Domain, id, context.RequestAborted))
        {
            case ReportDecisionOutcome.Decided:
                return PageRedirect.Of(context, $"{ScreenPaths.Reports}?{ReportsScreen.RejectedMark}");
            case ReportDecisionOutcome.NotFound:
                return ScreenResult.NotFound(context);
            case ReportDecisionOutcome.NotRecorded:
                return Asked(context, found.Report, notRecorded: true);
            case ReportDecisionOutcome.OwnReport:
                return Shown(context, found with { Refused = true });
            case ReportDecisionOutcome.AlreadyDecided:
                var (now, gone) = await FoundAsync(id, context, reports, desk);
                return now is null ? gone! : Shown(context, now with { Decided = true });
            default:
                throw new ArgumentOutOfRangeException(nameof(id), id, "The rejection ended in a way the screen does not answer.");
        }
    }

    // The report of the domain of work with the facts of its item, or the answer in their place. A report the domain does not hold is a refusal the gate writes, as of an item.
    internal static async Task<(Found? Found, IResult? Answer)> FoundAsync(long id, HttpContext context, PersonalDataReports? reports, ItemDesk? desk)
    {
        if (reports is null || desk is null)
        {
            return (null, ScreenResult.Unavailable(context));
        }

        var active = await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync);
        if (id <= 0 || active is not { Id: var domain } || RequestReader.SessionOf(context) is not { } person)
        {
            return (null, ScreenResult.NotFound(context));
        }

        if (await reports.FindAsync(ContentActor.Person(person), domain, id, context.RequestAborted) is not { } report
            || await desk.FactsAsync(person, domain, report.ItemId, context.RequestAborted) is not { } facts)
        {
            await ScreenGate.RefusedAsync(context, AccessRefusal.NotReached);
            return (null, ScreenResult.NotFound(context));
        }

        return (new Found(reports, desk, report, facts) { Reader = person, Domain = domain }, null);
    }

    internal static RazorComponentResult<ScreenFrame> Shown(HttpContext context, Found found)
    {
        var page = ScreenResult.Of(context, typeof(ReportScreen), ReportScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReportScreen.Report)] = found.Report,
            [nameof(ReportScreen.Batch)] = found.Facts.Entry.Batch,
            [nameof(ReportScreen.Emptied)] = found.Facts.Emptied is not null,
            [nameof(ReportScreen.Readings)] = found.Facts.Readings,
            [nameof(ReportScreen.Read)] = found.Read,
            [nameof(ReportScreen.Repeated)] = found.Repeated,
            [nameof(ReportScreen.Decided)] = found.Decided,
            [nameof(ReportScreen.Changed)] = found.Changed,
            [nameof(ReportScreen.IsOwn)] = found.IsOwn,
        });
        if (found.Repeated || found.Decided || found.Changed || found.Refused)
        {
            page.StatusCode = StatusCodes.Status409Conflict;
        }

        return page;
    }

    private static RazorComponentResult<ScreenFrame> Asked(HttpContext context, PersonalDataReport report, bool notRecorded)
    {
        var page = ScreenResult.Of(context, typeof(ReportRejectionScreen), ReportRejectionScreen.Title, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ReportRejectionScreen.Report)] = report,
            [nameof(ReportRejectionScreen.NotRecorded)] = notRecorded,
        });
        if (notRecorded)
        {
            page.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }

        return page;
    }

    // What the routes of one report work with: the report, the facts of its item, and what the request made of them.
    internal sealed record Found(PersonalDataReports Reports, ItemDesk Desk, PersonalDataReport Report, ItemDesk.ItemFacts Facts)
    {
        public long Reader { get; init; }

        public int Domain { get; init; }

        public ContentReadResult? Read { get; init; }

        public bool Repeated { get; init; }

        public bool Decided { get; init; }

        public bool Changed { get; init; }

        public bool Refused { get; init; }

        public bool IsOwn => Report.State == ReportState.Open && Report.ReportedBy == Reader;
    }
}
