using System.Globalization;
using Core.Host.Screens;

namespace Core.Host.Endpoints;

/// <summary>What the form of a screen answers when the session repeats an act within the window of its limit.</summary>
internal static class Repetition
{
    /// <summary>Null when the session is admitted; otherwise the way back to the screen given, with the seconds to wait in the address.</summary>
    internal static IResult? Refused(HttpContext context, RepetitionLimit limit, string screen)
    {
        var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        return limit.Admit(SessionCookie.Read(context.Request) ?? string.Empty, now) is { } left
            ? PageRedirect.Of(context, string.Create(CultureInfo.InvariantCulture, $"{screen}?{RepetitionNotice.Key}={Math.Ceiling(left.TotalSeconds)}"))
            : null;
    }

    /// <summary>The seconds to wait the address carries; none when it carries no wait the limit could have given.</summary>
    internal static int? WaitOf(HttpContext context) =>
        int.TryParse(context.Request.Query[RepetitionNotice.Key], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds >= 1 && seconds <= RepetitionLimit.Window.TotalSeconds
            ? seconds
            : null;
}
