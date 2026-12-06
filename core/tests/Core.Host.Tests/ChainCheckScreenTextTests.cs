using System.Text.RegularExpressions;
using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>The screen that asks for a verification in the pattern of decision 0058 (issue 873): no explaining paragraph, and each notice in one sentence.</summary>
public sealed class ChainCheckScreenTextTests
{
    [Fact]
    public async Task TheScreenHasNoExplainingParagraph()
    {
        var page = await ScreenPattern.RenderAsync(typeof(ChainCheckScreen), new Dictionary<string, object?>());

        ScreenPattern.HasNoLead(page);
    }

    [Fact]
    public async Task TheWaitAndTheFailureAreEachOneSentence()
    {
        var page = await ScreenPattern.RenderAsync(typeof(ChainCheckScreen), new Dictionary<string, object?>
        {
            ["WaitSeconds"] = 30,
            ["RetryAt"] = new DateTimeOffset(2026, 12, 1, 14, 30, 0, TimeSpan.Zero),
            ["Unfinished"] = true,
        });

        const string asked = "</span> Você pediu uma verificação há pouco: tente de novo a partir de";
        var wait = new Regex(asked + @"\s*<time [^>]+>[^<]+</time>\s*, daqui a 30 segundos\.</p>", RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.Matches(wait, page);
        Assert.Contains("</span> A verificação não chegou ao fim e nada entrou no histórico: peça de novo.</p>", page, StringComparison.Ordinal);
        Assert.Contains("Verificando a cadeia; a espera cresce com o tamanho dela.", page, StringComparison.Ordinal);
    }
}
