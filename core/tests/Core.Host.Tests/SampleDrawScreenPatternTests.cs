using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The draw of a sample in the pattern of decision 0058 (issue 887): a title of up to five words, no explaining paragraph, the state of the sample as a mark and not a notice, no section in
/// a box, and the rules of the draw folded under "Como funciona".
/// </summary>
public sealed class SampleDrawScreenPatternTests
{
    [Theory]
    [InlineData(5, true, "Não sorteada")]
    [InlineData(null, true, "Tamanho da amostra não declarado")]
    [InlineData(5, false, "Lote já decidido")]
    public async Task TheDrawSaysItsStateAsAMarkUnderAShortTitle(int? declared, bool open, string state)
    {
        var page = await DrawAsync(declared, open);

        ScreenPattern.TitleHasAtMostFiveWords(page);
        ScreenPattern.HasNoLead(page);
        Assert.Equal(state, ScreenPattern.StatusOf(page));
        Assert.DoesNotContain("class=\"notice", page, StringComparison.Ordinal);
        Assert.Equal(0, ScreenPattern.Panels(page));
        Assert.Contains("href=\"/lotes\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheRulesOfTheDrawAreFolded()
    {
        var offered = await DrawAsync(5, true);
        var undeclared = await DrawAsync(null, true);

        ScreenPattern.IsFolded(offered, "A amostra não se escolhe, não se troca e não se sorteia de novo.");
        ScreenPattern.IsFolded(undeclared, "A instalação não declara o tamanho da amostra de revisão, e o lote fica aberto até que ele seja declarado na configuração.");
    }

    private static Task<string> DrawAsync(int? declared, bool open) =>
        ScreenPattern.RenderAsync(typeof(SampleDrawScreen), new Dictionary<string, object?>
        {
            ["Batch"] = 7L,
            ["Domain"] = "zqx-dominio",
            ["Declared"] = declared,
            ["Open"] = open,
            ["Action"] = "/lotes/7/amostra",
            ["Back"] = "/lotes",
        });
}
