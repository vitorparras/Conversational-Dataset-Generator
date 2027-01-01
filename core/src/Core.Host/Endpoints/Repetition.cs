using System.Globalization;
using Core.Host.Screens;

namespace Core.Host.Endpoints;

/// <summary>What the form of a screen answers when the session repeats an act within the window of its limit.</summary>
internal static class Repetition
{
    /// <summary>Null when the session is admitted; otherwise the way back to the screen given, with the seconds to wait in the address.</summary>
    internal static IResult? Refused(HttpContext context, RepetitionLimit limit, string screen) =>
        HeldFor(context, limit) is { } wait ? PageRedirect.Of(context, string.Create(CultureInfo.InvariantCulture, $"{screen}?{RepetitionNotice.Key}={wait}")) : null;

    /// <summary>Null when the session is admitted; otherwise the seconds to wait, for a form that is given back with what was typed.</summary>
    internal static int? HeldFor(HttpContext context, RepetitionLimit limit)
    {
        var (session, now) = AskedBy(context);
        return limit.Admit(session, now) is { } left ? SecondsOf(left) : null;
    }

    /// <summary>The seconds the session still has to wait, when the address says a request was refused; none once the wait is over, or when the session is under none.</summary>
    internal static int? WaitOf(HttpContext context, RepetitionLimit limit)
    {
        var (session, now) = AskedBy(context);
        return context.Request.Query.ContainsKey(RepetitionNotice.Key) && limit.LeftOf(session, now) is { } left ? SecondsOf(left) : null;
    }

    private static (string Session, DateTimeOffset Now) AskedBy(HttpContext context) =>
        (SessionCookie.Read(context.Request) ?? string.Empty, context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow());

    private static int SecondsOf(TimeSpan left) => (int)Math.Ceiling(left.TotalSeconds);
}
