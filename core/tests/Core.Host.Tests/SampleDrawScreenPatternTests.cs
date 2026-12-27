using Core.Host.Screens;
using Core.Host.Submissions;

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

    [Fact]
    public async Task ABatchBeingWrittenOffersNoDrawAndNoRejection()
    {
        var page = await DrawAsync(5, true, SubmissionStanding.Recording);

        ScreenPattern.HasNoLead(page);
        Assert.Equal("Gravando", ScreenPattern.StatusOf(page));
        Assert.Contains("O material ainda está sendo gravado. A amostra só se sorteia quando a gravação terminar.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<form", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(null)]
    public async Task AnInterruptedBatchOffersItsRejectionInThePlaceOfTheDraw(int? declared)
    {
        var page = await DrawAsync(declared, true, SubmissionStanding.Interrupted);

        ScreenPattern.HasNoLead(page);
        Assert.Equal("Envio interrompido", ScreenPattern.StatusOf(page));
        Assert.Contains("Rejeite o lote, na revisão da amostra, e envie o arquivo de novo.", page, StringComparison.Ordinal);
        Assert.Contains("action=\"/lotes/7/interrompido\"", page, StringComparison.Ordinal);
        Assert.Contains("Rejeitar o lote interrompido", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Sortear a amostra", page, StringComparison.Ordinal);
    }

    private static Task<string> DrawAsync(int? declared, bool open, SubmissionStanding standing = SubmissionStanding.Ended) =>
        ScreenPattern.RenderAsync(typeof(SampleDrawScreen), new Dictionary<string, object?>
        {
            ["Batch"] = 7L,
            ["Domain"] = "zqx-dominio",
            ["Declared"] = declared,
            ["Open"] = open,
            ["Standing"] = standing,
            ["Action"] = "/lotes/7/amostra",
            ["RejectAction"] = "/lotes/7/interrompido",
            ["Back"] = "/lotes",
        });
}
