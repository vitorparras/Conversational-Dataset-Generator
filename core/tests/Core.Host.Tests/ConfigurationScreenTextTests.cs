using Core.Host.Screens;
using Core.Platform.Configuration;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the configuration in the pattern of decision 0058 (issue 874): no explaining paragraph, no notice for what is a state of the screen, and how a value changes folded after the
/// table.
/// </summary>
public sealed class ConfigurationScreenTextTests
{
    [Fact]
    public async Task HowAValueChangesIsFoldedAfterTheTableWithNoNotice()
    {
        var page = await ScreenPattern.RenderAsync(typeof(ConfigurationScreen), new Dictionary<string, object?>
        {
            ["Entries"] = new EffectiveEntry[] { new("Session:IdleTimeout", "00:30:00", ConfigurationOrigin.File) },
        });

        ScreenPattern.HasNoLead(page);
        Assert.DoesNotContain("class=\"notice", page, StringComparison.Ordinal);
        ScreenPattern.IsFolded(page, "Esta tela só mostra.");
        ScreenPattern.IsFolded(page, "De uma chave de segredo aparecem só o nome e a origem.");
        Assert.InRange(page.IndexOf("id=\"chaves-tabela-legenda\"", StringComparison.Ordinal), 0, page.IndexOf("<details class=\"more\">", StringComparison.Ordinal));
    }
}
