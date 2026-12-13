using System.Globalization;
using Core.Host.Screens;
using Core.Persistence.People;
using Core.Persistence.ServerGuarantees;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// The screen of the server's log (issue #606): what the database server says it saw in an interval of up to seven days, each line beside what the chain says of it. Only the function
/// of audit reaches it (policy 006); who has any other gets the answer of a route that does not exist.
/// </summary>
internal static class ServerLogScreensEndpoint
{
    /// <summary>The place in the menu, before the custody chain.</summary>
    private const int Place = 92;

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapGet(ScreenPaths.ServerLog, ShowAsync).WithMetadata(ScreenAccess.Of(ServerLogScreen.Title, Place, PersonFunctions.Audit));

    /// <summary>
    /// The lines of the interval, the newest first, one page of them. A refused field, or more lines than an answer carries, is said on the screen; a log that cannot be read is the
    /// screen with 503 and goes to the host's log with the file and the type of the failure, as the route of the log does; a chain that cannot be read is the page of unavailability.
    /// </summary>
    private static async Task<IResult> ShowAsync(
        HttpContext context, [FromServices] ServerAuditLog log, [FromServices] AuditComparer comparer, [FromServices] TimeProvider clock, [FromServices] ILoggerFactory loggers)
    {
        var query = context.Request.Query;
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var screen = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(ServerLogScreen.From)] = Typed(query[ServerLogScreen.FromKey], today.AddDays(-1)),
            [nameof(ServerLogScreen.Until)] = Typed(query[ServerLogScreen.UntilKey], today),
        };
        var (start, end, problem) = ServerLogScreen.IntervalOf((string?)screen[nameof(ServerLogScreen.From)], (string?)screen[nameof(ServerLogScreen.Until)]);
        if (problem != ServerLogScreen.Problem.None)
        {
            return Shown(context, screen, problem);
        }

        ServerAuditReading reading;
        try
        {
            reading = await log.ReadAsync(start, end, AuditEndpoint.MaxEntries + 1, context.RequestAborted);
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            loggers.CreateLogger(nameof(ServerLogScreensEndpoint)).Unreadable(unreadable.Data[ServerAuditLog.FileKey] as string ?? "(desconhecido)", unreadable.GetType().Name);
            var page = Shown(context, screen, ServerLogScreen.Problem.Unreadable);
            page.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return page;
        }

        if (reading.Entries.Count > AuditEndpoint.MaxEntries)
        {
            return Shown(context, screen, ServerLogScreen.Problem.TooMany);
        }

        foreach (var file in reading.CutOffFiles)
        {
            loggers.CreateLogger(nameof(ServerLogScreensEndpoint)).CutOff(file);
        }

        AuditCompared compared;
        try
        {
            compared = await comparer.CompareAsync(reading, start, end, context.RequestAborted);
        }
        catch (NpgsqlException)
        {
            return ScreenResult.Unavailable(context);
        }

        var differences = compared.Differences;
        var newest = reading.Entries.OrderByDescending(entry => entry.At).ToList();
        var pages = Math.Max(1, (newest.Count + ServerLogScreen.PageSize - 1) / ServerLogScreen.PageSize);
        var number = Math.Min(pages, int.TryParse(query[ServerLogScreen.PageKey], NumberStyles.None, CultureInfo.InvariantCulture, out var asked) && asked > 0 ? asked : 1);
        screen[nameof(ServerLogScreen.Lines)] = newest.Skip((number - 1) * ServerLogScreen.PageSize).Take(ServerLogScreen.PageSize)
            .Select(entry => new ServerLogScreen.Line(entry, AuditComparison.VerdictOf(entry, comparer.Database, differences))).ToList();
        screen[nameof(ServerLogScreen.Total)] = newest.Count;
        screen[nameof(ServerLogScreen.Page)] = number;
        screen[nameof(ServerLogScreen.Conforms)] = !differences.Any(found => found.KnownGap is null && found.Seen > found.Recorded);
        screen[nameof(ServerLogScreen.ApplicationRole)] = comparer.ApplicationRole;
        screen[nameof(ServerLogScreen.Database)] = comparer.Database;
        return Shown(context, screen, ServerLogScreen.Problem.None);
    }

    /// <summary>The day the address carries, or the one given when it carries none.</summary>
    private static string Typed(string? typed, DateOnly otherwise) => string.IsNullOrEmpty(typed) ? otherwise.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : typed;

    private static RazorComponentResult<ScreenFrame> Shown(HttpContext context, Dictionary<string, object?> screen, ServerLogScreen.Problem problem)
    {
        screen[nameof(ServerLogScreen.Error)] = problem;
        return ScreenResult.Of(context, typeof(ServerLogScreen), ServerLogScreen.Title, screen);
    }
}
