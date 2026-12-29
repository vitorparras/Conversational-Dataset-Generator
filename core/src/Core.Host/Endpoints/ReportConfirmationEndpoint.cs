using System.Globalization;
using Core.Host.Screens;
using Core.Ingestion.Pseudonymizing;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reporting;
using Core.Persistence.People;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Found = Core.Host.Endpoints.ReportScreensEndpoint.Found;
using Problem = Core.Host.Screens.ReportConfirmationScreen.Problem;

namespace Core.Host.Endpoints;

/// <summary>
/// The confirmation of a report of personal data, on a page of its own and with every open report of its item, since the replacement of one span changes the text the others were made
/// on. The address opens no text; the page is posted to, first to open the spans and then with the decisions, and a decision on what the person did not see is refused with the list of now.
/// </summary>
internal static class ReportConfirmationEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        _ = endpoints.MapGet(ScreenPaths.ReportConfirmation, AskAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
        _ = endpoints.MapPost(ScreenPaths.ReportConfirmation, PostAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Curation));
    }

    private static async Task<IResult> AskAsync(long id, HttpContext context, [FromServices] PersonalDataReports? reports, [FromServices] ItemDesk? desk)
    {
        var (found, answer) = await StandingAsync(id, context, reports, desk);
        return found is null ? answer! : Asked(context, found, Problem.None);
    }

    private static async Task<IResult> PostAsync(
        long id, HttpContext context, [FromServices] PersonalDataReports? reports, [FromServices] ItemReports? items, [FromServices] ItemDesk? desk)
    {
        var (found, answer) = items is null ? (null, ScreenResult.Unavailable(context)) : await StandingAsync(id, context, reports, desk);
        if (found is null)
        {
            return answer!;
        }

        var form = await RequestReader.FormAsync(context);
        if (form?[ReportConfirmationScreen.ReportsKey].ToString() is not { Length: > 0 } seen)
        {
            var readings = long.TryParse(form?[ItemScreen.SeenKey], NumberStyles.None, CultureInfo.InvariantCulture, out var counted) ? counted : -1;
            return await OpenAsync(context, items!, found, new Opening(readings));
        }

        var spans = seen.Split(';');
        var chosen = spans.Select((span, at) => KeyValuePair.Create(span, form[ReportConfirmationScreen.MarkerKeyOf(at + 1)].ToString()))
            .Where(choice => choice.Value == ReportConfirmationScreen.RejectedChoice || ReportConfirmationScreen.KindOf(choice.Value) is not null)
            .DistinctBy(choice => choice.Key, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
        return chosen.Count < spans.Length
            ? await OpenAsync(context, items!, found, new Opening(found.Facts.Readings) { Said = Problem.Unchosen, Chosen = chosen })
            : await DecideAsync(context, items!, found, chosen);
    }

    private static async Task<IResult> DecideAsync(HttpContext context, ItemReports items, Found found, Dictionary<string, string> chosen)
    {
        var decision = new ItemDecision(found.Reader, found.Domain, found.Report.ItemId, [.. chosen.Select(choice => new SpanDecision(ReportsOf(choice.Key), DrawOf(choice.Value)))]);
        var outcome = await found.Desk.DecideAsync(items, decision, context.RequestAborted);
        switch (outcome)
        {
            case ItemDecisionOutcome.Decided:
                var mark = chosen.Values.All(choice => choice == ReportConfirmationScreen.RejectedChoice) ? ReportsScreen.RejectedMark : ReportsScreen.ConfirmedMark;
                return PageRedirect.Of(context, $"{ScreenPaths.Reports}?{mark}");
            case ItemDecisionOutcome.NotCuration:
                return Asked(context, found, Problem.NotCuration);
            case ItemDecisionOutcome.OwnReport:
                return Asked(context, found, Problem.OwnReport);
            case ItemDecisionOutcome.NotRecorded:
                return Asked(context, found, Problem.NotRecorded);
            case ItemDecisionOutcome.TextUnavailable:
                return ScreenResult.Unavailable(context);
            case ItemDecisionOutcome.Changed:
                var (now, answer) = await StandingAsync(found.Report.Id, context, found.Reports, found.Desk);
                return now is null ? answer! : await OpenAsync(context, items, now, new Opening(now.Facts.Readings) { Said = Problem.Changed });
            default:
                throw new ArgumentOutOfRangeException(nameof(items), outcome, "The decision ended in a way the screen does not answer.");
        }
    }

    // The report while it can still be confirmed, or the answer in its place: its own page, which says that it was decided or that its text is another.
    private static async Task<(Found? Found, IResult? Answer)> StandingAsync(long id, HttpContext context, PersonalDataReports? reports, ItemDesk? desk)
    {
        var (found, answer) = await ReportScreensEndpoint.FoundAsync(id, context, reports, desk);
        return found switch
        {
            null => (null, answer),
            { Report.State: not ReportState.Open } => (null, ReportScreensEndpoint.Shown(context, found with { Decided = true })),
            { IsOwn: true } => (null, ReportScreensEndpoint.Shown(context, found with { Refused = true })),
            { Report.SameText: false } => (null, ReportScreensEndpoint.Shown(context, found with { Changed = true })),
            _ => (found, null),
        };
    }

    // The text first and the reports after it: they say which spans are still of the text read. With one of the reader among them there is nothing to decide, and no text is read.
    private static async Task<IResult> OpenAsync(HttpContext context, ItemReports items, Found found, Opening opening)
    {
        if ((await items.ReadAsync(ContentActor.Person(found.Reader), found.Domain, found.Report.ItemId, context.RequestAborted)).Reports.Any(report => report.ReportedBy == found.Reader))
        {
            return Asked(context, found, Problem.OwnReport);
        }

        var read = await found.Desk.TextAsync(found.Reader, found.Domain, found.Report.ItemId, opening.Seen, context.RequestAborted);
        switch (read)
        {
            case null:
                return ScreenResult.Unavailable(context);
            case { Outcome: ContentReadOutcome.WithoutGrant }:
                return ScreenResult.WithoutGrant(context);
            case { Outcome: ContentReadOutcome.Repeated }:
                var (again, gone) = await StandingAsync(found.Report.Id, context, found.Reports, found.Desk);
                return again is null ? gone! : Asked(context, again, Problem.Repeated);
            case { Outcome: ContentReadOutcome.Read, Text: { } text }:
                var open = await items.ReadAsync(ContentActor.Person(found.Reader), found.Domain, found.Report.ItemId, context.RequestAborted);
                return open.Reports.Any(report => report.Id == found.Report.Id)
                    ? Asked(context, found, opening.Said, new(StringComparer.Ordinal)
                    {
                        [nameof(ReportConfirmationScreen.Text)] = text,
                        [nameof(ReportConfirmationScreen.Open)] = open,
                        [nameof(ReportConfirmationScreen.Chosen)] = opening.Chosen,
                    })
                    : (await StandingAsync(found.Report.Id, context, found.Reports, found.Desk)).Answer ?? ScreenResult.NotFound(context);
            default:
                return ReportScreensEndpoint.Shown(context, found with { Read = read });
        }
    }

    private static RazorComponentResult<ScreenFrame> Asked(HttpContext context, Found found, Problem said, Dictionary<string, object?>? opened = null)
    {
        var page = ScreenResult.Of(context, typeof(ReportConfirmationScreen), ReportConfirmationScreen.Title, new Dictionary<string, object?>(opened ?? [], StringComparer.Ordinal)
        {
            [nameof(ReportConfirmationScreen.Report)] = found.Report,
            [nameof(ReportConfirmationScreen.Readings)] = found.Facts.Readings,
            [nameof(ReportConfirmationScreen.Said)] = said,
        });
        page.StatusCode = said switch
        {
            Problem.Repeated or Problem.Changed or Problem.OwnReport => StatusCodes.Status409Conflict,
            Problem.NotCuration => StatusCodes.Status403Forbidden,
            Problem.NotRecorded => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status200OK,
        };
        return page;
    }

    // What is not a number names no report, and the decision is then refused as one on a list that is not the one of now.
    private static List<long> ReportsOf(string span) =>
        [.. span.Split(',').Select(id => long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var report) ? report : 0)];

    private static Func<string>? DrawOf(string choice) =>
        ReportConfirmationScreen.KindOf(choice) is { } kind ? () => new MarkerDraw().Draw(kind, _ => false).Text : null;

    // How the text is asked: the readings the page saw, and what it says and shows chosen when the question is put again.
    private sealed record Opening(long Seen)
    {
        public Problem Said { get; init; }

        public Dictionary<string, string> Chosen { get; init; } = new(StringComparer.Ordinal);
    }
}
