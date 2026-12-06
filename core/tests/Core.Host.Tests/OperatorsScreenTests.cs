using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.People;

namespace Core.Host.Tests;

/// <summary>
/// The list of people in the pattern of decision 0058 (issue 882): no explaining paragraph and no panels one after another, the total as a line of situation, the filter folded after the list, and
/// the notice of a registration in one sentence.
/// </summary>
public sealed class OperatorsScreenTests
{
    private static readonly ListedPerson[] Listed = [new(3, "zqx-ativa", PersonFunctions.Accepted[0], Active: true), new(4, "zqx-inativa", PersonFunctions.Accepted[0], Active: false)];

    [Fact]
    public async Task TheTotalIsALineOfSituationAndTheFilterIsFoldedAfterTheListWithNoPanel()
    {
        var page = await ShownAsync(registered: null);

        ScreenPattern.HasNoLead(page);
        Assert.DoesNotContain("class=\"panel", page, StringComparison.Ordinal);
        _ = Assert.Single(new Regex("button--primary", RegexOptions.None, TimeSpan.FromSeconds(1)).Matches(page));
        Assert.Matches(new Regex("<div class=\"status\">\\s*<span id=\"lista-titulo\">2 pessoas</span>\\s*<a [^>]*class=\"button button--primary\"", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
        var list = page.IndexOf("aria-label=\"Pessoas\"", StringComparison.Ordinal);
        var filter = page.IndexOf("<details id=\"filtro\" class=\"more\">", StringComparison.Ordinal);
        Assert.InRange(list, 0, filter);
    }

    [Fact]
    public async Task TheNoticeOfARegistrationIsOneSentence()
    {
        var page = await ShownAsync(registered: "zqx-nova");

        Assert.Matches(new Regex(@"</span> zqx-nova foi cadastrada, sem nenhuma concessão de domínio\.</p>", RegexOptions.None, TimeSpan.FromSeconds(1)), page);
    }

    private static Task<string> ShownAsync(string? registered) =>
        ScreenPattern.RenderAsync(typeof(OperatorsScreen), new Dictionary<string, object?> { ["Page"] = new PersonPage(Listed, Listed.Length, 1), ["Registered"] = registered });
}
