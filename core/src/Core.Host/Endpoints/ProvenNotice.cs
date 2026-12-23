using Core.Host.Marking;

namespace Core.Host.Endpoints;

/// <summary>
/// The notice of what was just recorded, told by a mark in the address the sending takes the person to, so that a reload never posts it again. The address alone proves nothing: typed, or of
/// another person, it says nothing.
/// </summary>
internal static class ProvenNotice
{
    /// <summary>Takes the person to the screen, with the mark and the proof that the notice is theirs.</summary>
    internal static IResult Redirect(HttpContext context, string screen, string mark)
    {
        var proof = context.RequestServices.GetService<OpenedForms>()?.Told(NoticeOf(screen, mark), RequestReader.ReaderOf(context));
        return PageRedirect.Of(context, $"{NoticeOf(screen, mark)}={proof}");
    }

    /// <summary>Whether the page asked for shows the notice of the mark, which a page that answers a sending never does.</summary>
    internal static bool IsShown(HttpContext context, string screen, string mark) =>
        HttpMethods.IsGet(context.Request.Method)
        && context.Request.Query.TryGetValue(mark, out var proof)
        && context.RequestServices.GetService<OpenedForms>()?.Tells(NoticeOf(screen, mark), proof, RequestReader.ReaderOf(context)) == true;

    private static string NoticeOf(string screen, string mark) => $"{screen}?{mark}";
}
