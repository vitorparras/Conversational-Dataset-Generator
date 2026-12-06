using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.Content.Emptying;

namespace Core.Host.Tests;

/// <summary>
/// The screen that finds an item to empty in the pattern of decision 0058 (issue 877): no explaining paragraph, seeing the item as the one primary action, who emptied and when folded, and the
/// rule of the business folded.
/// </summary>
public sealed class EmptyingScreenTextTests
{
    private static readonly EmptyingScreen.Record Done = new(new DateTimeOffset(2026, 12, 1, 14, 30, 0, TimeSpan.Zero), "zqx-pessoa", EmptyingMotive.RemovalRequestedBySubject, "PROT-0042");

    [Fact]
    public async Task SeeingTheItemIsThePrimaryActionAndTheRuleIsFolded()
    {
        var page = await ShownAsync(new EmptyingScreen.Item(118, null));

        ScreenPattern.HasNoLead(page);
        _ = Assert.Single(Pattern("button--primary").Matches(page));
        Assert.Matches(Pattern("<button id=\"ver-item\" class=\"button button--primary\""), page);
        Assert.Matches(Pattern("class=\"button button--secondary\" href=\"[^\"]+\">Seguir para o esvaziamento</a>"), page);
        ScreenPattern.IsFolded(page, "Ao esvaziar, o item perde os textos bruto, sanitizado e pseudonimizado e os mapas de reversão que tiver.");
        ScreenPattern.IsFolded(page, "Ficam o identificador, a marca de esvaziado e o registro.");
        Assert.DoesNotContain("item-dica", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhoEmptiedAndWhenAreFoldedAfterTheStateAndTheMotive()
    {
        var page = await ShownAsync(new EmptyingScreen.Item(118, Done));
        var folded = page.IndexOf("<details class=\"more\"><summary>Quem executou e quando</summary>", StringComparison.Ordinal);

        Assert.InRange(page.IndexOf("<dt>Motivo</dt>", StringComparison.Ordinal), 0, folded);
        foreach (var term in new[] { "<dt>Quando</dt>", "<dt>Quem executou</dt>", "<dt>Quem pediu (protocolo)</dt>" })
        {
            Assert.InRange(page.IndexOf(term, StringComparison.Ordinal), folded, page.IndexOf("</details>", folded, StringComparison.Ordinal));
        }
    }

    private static Regex Pattern(string text) => new(text, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static Task<string> ShownAsync(EmptyingScreen.Item item) =>
        ScreenPattern.RenderAsync(typeof(EmptyingScreen), new Dictionary<string, object?> { ["Domain"] = "ZQX_A", ["Typed"] = "118", ["Shown"] = item });
}
