using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

internal sealed partial class DomainReads
{
    /// <summary>The value of each parameter the readings take, as the database writes it, by its name; null for a filter that is not set.</summary>
    private Dictionary<string, string?> ValuesOf(Asking asking)
    {
        var after = PopulatedDomain.BaseOf(asking.Domain);
        var values = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["domain"] = Text(asking.Domain),
            ["after"] = Text(after),
            ["upto"] = Text(after + 99),
            ["person"] = Text(asking.Turn < PopulatedDomain.Turns ? asking.Turn : 1),
            ["people"] = "{1,2}",
            ["asker"] = "1",
            ["version"] = asking.Turn == 1 ? Text(after + 3) : "v" + Text(asking.Turn),
            ["whole"] = asking.Turn % 2 == 0 ? "true" : "false",
            ["state"] = asking.Turn == 1 ? null : "open",
            ["form"] = asking.Turn < 4 ? "conversation" : null,
            ["marker"] = "PESSOA_" + (after + asking.Turn).ToString("D8", CultureInfo.InvariantCulture),
            ["digest"] = DigestOf(asking.Domain, asking.Turn),
            ["digests"] = "{" + DigestOf(asking.Domain, 1) + "}",
            ["annotation"] = "Anotação",
            ["curation"] = "Curadoria do acervo",
            ["label"] = "AAA-AA2",
            ["replicated"] = "once",
            ["mine"] = "false",
            ["lifetime"] = "30 days",
            ["newest"] = "2",
            ["skip"] = "0",
        };
        SetAll(values, Text(after + asking.Turn), "id", "item", "batch", "campaign", "divergence", "request", "entry", "rerun", "target", "replaces");
        SetAll(values, "{" + Text(after + asking.Turn) + "," + Text(after + 10 + asking.Turn) + "}", "items", "ids");
        SetAll(values, "50", "limit", "take", "size");
        SetAll(values, at, "now", "at");
        SetAll(values, DateTimeOffset.Parse(at, CultureInfo.InvariantCulture).AddDays(1).ToString("O", CultureInfo.InvariantCulture), "held");
        SetAll(values, null, "condition", "origin", "submitter", "standing", "start", "end", "mark", "selection", "from", "until", "drafted");
        return values;
    }

    private static void SetAll(Dictionary<string, string?> values, string? value, params string[] names)
    {
        foreach (var name in names)
        {
            values.Add(name, value);
        }
    }

    private static string DigestOf(int domain, int turn) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"zqx-{Text(domain)}-{Text(turn)}")));

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(?<![@\w])@(\w+)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Placeholder();

    /// <summary>Who asks, and for the keys of which domain and turn.</summary>
    internal sealed record Asking(string Actor, int Domain, int Turn);
}
