using Core.Host.Screens;
using Core.Persistence.Domains;

namespace Core.Host.Tests;

/// <summary>The screen of the domains in the pattern of decision 0058 (issue 876): no explaining paragraph, and the suspended writing as a mark on a line of situation, never as a notice.</summary>
public sealed class DomainsScreenTextTests
{
    [Fact]
    public async Task TheSuspendedWritingIsAMarkOnALineOfSituationWithNoNotice()
    {
        var page = await ScreenPattern.RenderAsync(typeof(DomainsScreen), new Dictionary<string, object?>
        {
            ["WritesSuspended"] = true,
            ["Domains"] = new ListedDomain[] { new(1, "ZQX_A", new DateTimeOffset(2026, 12, 1, 14, 30, 0, TimeSpan.Zero), null, null) },
        });

        ScreenPattern.HasNoLead(page);
        Assert.DoesNotContain("class=\"notice", page, StringComparison.Ordinal);
        Assert.Contains("<div class=\"status\"><span class=\"mark mark--bad\">", page, StringComparison.Ordinal);
        Assert.Contains("Escrita suspensa</span> A última verificação da cadeia de custódia não conferiu; a leitura continua.</div>", page, StringComparison.Ordinal);
        ScreenPattern.IsFolded(page, "Quem administra o servidor vê o estado na tela da custódia.");
    }
}
