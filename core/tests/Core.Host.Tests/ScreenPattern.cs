using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests;

/// <summary>What a rendered screen shows of the pattern of decision 0058: no explaining paragraph under the title, and the rule of the business folded away under "Como funciona".</summary>
internal static class ScreenPattern
{
    private const string Folded = "<details class=\"more\"><summary>Como funciona</summary>";

    /// <summary>The screen as the server renders it, with no database reached.</summary>
    public static async Task<string> RenderAsync(Type screen, IDictionary<string, object?> given)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync(screen, ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }

    /// <summary>The page has no explaining paragraph under the title.</summary>
    public static void HasNoLead(string page)
    {
        Assert.DoesNotMatch(new Regex(@"</h1>\s*<p[ >]", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
        Assert.DoesNotContain("class=\"lead\"", page, StringComparison.Ordinal);
    }

    /// <summary>The text is shown only inside the folded "Como funciona", never in front.</summary>
    public static void IsFolded(string page, string text)
    {
        var start = page.IndexOf(Folded, StringComparison.Ordinal);
        Assert.True(start >= 0, "The page has no folded \"Como funciona\".");
        var end = page.IndexOf("</details>", start, StringComparison.Ordinal);
        var at = page.IndexOf(text, StringComparison.Ordinal);

        Assert.InRange(at, start, end);
        Assert.Equal(at, page.LastIndexOf(text, StringComparison.Ordinal));
    }
}
