using System.Net;
using System.Text.RegularExpressions;

namespace Core.Tests.Integration.Hosts;

/// <summary>The screen of the configuration in force as the built host answers it, read a key at a time.</summary>
internal static class ConfigurationPage
{
    public const string FromArgument = "Argumento da linha de comando";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    /// <summary>The page the host answers to the person of its session, with its entities decoded, so that it reads as the browser shows it.</summary>
    public static async Task<string> ReadAsync(AuthenticatedHost host, CancellationToken cancellationToken)
    {
        using var response = await host.GetAsync("/configuracao", cancellationToken);
        _ = response.EnsureSuccessStatusCode();
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>The row of the key on the page: the value inside its code, or the words the mark of a value absent or hidden says, without the sign the mark draws.</summary>
    public static ConfigurationRow RowOf(string page, string key)
    {
        var row = Regex.Match(
            page,
            $"<code>{Regex.Escape(key)}</code></th>\\s*<td data-header=\"Valor\" role=\"cell\">(?<value>.*?)</td>\\s*<td data-header=\"Origem\" role=\"cell\">(?<origin>[^<]*)</td>",
            RegexOptions.Singleline,
            Timeout);
        Assert.True(row.Success, $"The page shows no row of {key}.");
        var cell = row.Groups["value"].Value;
        var code = Regex.Match(cell, "^<code>(?<value>[^<]*)</code>", RegexOptions.None, Timeout);
        var marked = Regex.Replace(Regex.Replace(cell, "<span class=\"mark__shape\"[^>]*>[^<]*</span>", string.Empty, RegexOptions.None, Timeout), "<[^>]+>", string.Empty, RegexOptions.None, Timeout);
        return new ConfigurationRow(code.Success ? code.Groups["value"].Value : marked, row.Groups["origin"].Value);
    }
}
