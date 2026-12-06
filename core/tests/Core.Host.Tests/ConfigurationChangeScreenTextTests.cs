using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Host.Settings;
using Core.Persistence.Settings;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the changes of configuration in the pattern of decision 0058 (issue 875): no explaining paragraph and no panels, sending for approval as the one primary action with approving
/// after it, who proposed and when folded on each change, and the rule of which keys change here folded.
/// </summary>
public sealed class ConfigurationChangeScreenTextTests
{
    [Fact]
    public async Task SendingIsTheOnePrimaryActionAndTheRuleIsFoldedWithNoPanel()
    {
        var page = await ShownAsync();

        ScreenPattern.HasNoLead(page);
        Assert.DoesNotContain("class=\"panel", page, StringComparison.Ordinal);
        _ = Assert.Single(Pattern("button--primary").Matches(page));
        Assert.Matches(Pattern("<button id=\"enviar-alteracao\" class=\"button button--primary\""), page);
        Assert.Matches(Pattern("<button id=\"aprovar-41\" class=\"button button--secondary\""), page);
        ScreenPattern.IsFolded(page, "Só as chaves de tempo e de trabalho mudam aqui.");
        ScreenPattern.IsFolded(page, "Uma alteração só vale quando outra pessoa da Administração técnica aprova.");
        Assert.Contains("class=\"field__hint\">Duração como 00:30:00; prazos e custo das senhas em números inteiros.</p>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("chave-dica", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhoProposedAndWhenAreFoldedOnEachChange()
    {
        var page = await ShownAsync();

        Assert.Matches(Pattern("<details class=\"more\"><summary>Quem propôs e quando</summary>\\s*<p>Proposta por zqx-outra em <time "), page);
    }

    private static Regex Pattern(string text) => new(text, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static Task<string> ShownAsync()
    {
        var change = new SubmittedChange
        {
            Id = 41,
            Key = "Session:IdleTimeout",
            Value = "00:45:00",
            Motive = ChangeMotives.All[0],
            AuthorId = 9,
            SubmittedAt = new DateTimeOffset(2026, 12, 1, 14, 30, 0, TimeSpan.Zero),
            Sequence = 41,
            Decided = false,
        };
        return ScreenPattern.RenderAsync(typeof(ConfigurationChangeScreen), new Dictionary<string, object?>
        {
            ["Keys"] = new Field.Option[] { new("Session:IdleTimeout", "Session:IdleTimeout") },
            ["Pending"] = new[] { new PendingChange(change, "zqx-outra") },
            ["Actor"] = 7L,
        });
    }
}
