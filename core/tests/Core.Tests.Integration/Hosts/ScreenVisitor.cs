using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;

namespace Core.Tests.Integration.Hosts;

/// <summary>A person at the screens of the host, by a session of their own.</summary>
internal sealed class ScreenVisitor
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);
    private readonly HttpClient client;
    private readonly string cookie;

    private ScreenVisitor(HttpClient client, string cookie) => (this.client, this.cookie) = (client, cookie);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<ScreenVisitor> EnterAsync(HttpClient client, string name, string password)
    {
        using var reply = await client.PostAsJsonAsync("/session", new { name, password }, Token);
        Assert.Equal(HttpStatusCode.NoContent, reply.StatusCode);
        return new ScreenVisitor(client, reply.Headers.GetValues("Set-Cookie").Single(line => line.StartsWith("__Host-sessao=", StringComparison.Ordinal)).Split(';')[0]);
    }

    internal async Task<HttpResponseMessage> SendAsync(HttpMethod method, string route, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(route, UriKind.Relative)) { Content = content };
        request.Headers.Add("Cookie", cookie);
        request.Headers.Accept.ParseAdd("text/html");
        return await client.SendAsync(request, Token);
    }

    internal async Task<HttpStatusCode> StatusAsync(string route)
    {
        using var reply = await SendAsync(HttpMethod.Get, route);
        return reply.StatusCode;
    }

    /// <summary>The page the fields sent lead to, with nothing done yet.</summary>
    internal async Task<string> AskAsync(string route, params (string Name, string Value)[] fields)
    {
        using var reply = await SendAsync(HttpMethod.Post, route, FormOf(fields));
        return await reply.Content.ReadAsStringAsync(Token);
    }

    /// <summary>What the pattern finds in the page of the route.</summary>
    internal async Task<List<string>> FindAsync(string route, string pattern)
    {
        using var reply = await SendAsync(HttpMethod.Get, route);
        return Find(await reply.Content.ReadAsStringAsync(Token), pattern);
    }

    /// <summary>What the pattern finds in the page, each once and in order; with nothing found, the page is told.</summary>
    internal static List<string> Find(string page, string pattern)
    {
        List<string> found = [.. Regex.Matches(page, pattern, RegexOptions.None, Limit).Select(match => WebUtility.HtmlDecode(match.Groups[1].Value)).Distinct(StringComparer.Ordinal)];
        Assert.True(found.Count > 0, $"No {pattern} in: {Words(page)}");
        return found;
    }

    /// <summary>Takes a step the host accepts, and gives the address it leads to; a page in its place is a refusal.</summary>
    internal Task<string> StepAsync(string route, params (string Name, string Value)[] fields) =>
        StepAsync(route, FormOf(fields));

    internal async Task<string> StepAsync(string route, HttpContent content)
    {
        using var reply = await SendAsync(HttpMethod.Post, route, content);
        Assert.True(reply.StatusCode == HttpStatusCode.SeeOther, $"{route} answered {reply.StatusCode}: {Words(await reply.Content.ReadAsStringAsync(Token))}");
        return reply.Headers.Location!.OriginalString;
    }

    /// <summary>Waits for what the host does in the background, and past the limit tells what the page says.</summary>
    internal async Task WaitAsync(Func<Task<bool>> holds, string page)
    {
        var limit = DateTime.UtcNow.AddMinutes(1);
        while (!await holds())
        {
            Assert.True(DateTime.UtcNow < limit, $"{page} did not come to it: {Words(string.Concat(await FindAsync(page, "(?s)<main(.*)</main>")))}");
            await Task.Delay(TimeSpan.FromMilliseconds(500), Token);
        }
    }

    private static FormUrlEncodedContent FormOf((string Name, string Value)[] fields) => new(fields.Select(field => KeyValuePair.Create(field.Name, field.Value)));

    private static string Words(string page) => Regex.Replace(page, @"(<[^>]*>|\s)+", " ", RegexOptions.None, Limit);
}
