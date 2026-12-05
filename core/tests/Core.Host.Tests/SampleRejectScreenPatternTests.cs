using Core.Host.Screens;

namespace Core.Host.Tests;

/// <summary>
/// The rejection of a batch in the pattern of decision 0058 (issue 888): what it does in one line of state and not in a notice, its rules folded, no section in a box, and the danger kept,
/// since the rejection removes the items of the batch and is not undone (phase 3, contratos.md, "Reprovação → remoção").
/// </summary>
public sealed class SampleRejectScreenPatternTests
{
    private const string Action = "/lotes/7/revisao";

    [Fact]
    public async Task TheRejectionSaysWhatItDoesInOneLineAndItsRulesAreFolded()
    {
        var page = await ScreenPattern.RenderAsync(typeof(SampleRejectScreen), new Dictionary<string, object?>
        {
            ["Batch"] = 7L,
            ["Position"] = 2,
            ["Action"] = $"{Action}/itens/2/achado",
            ["Back"] = Action,
        });

        ScreenPattern.HasNoLead(page);
        Assert.Equal("Um dado pessoal no item 2 da amostra reprova o lote 7 inteiro.", ScreenPattern.StatusOf(page));
        ScreenPattern.IsFolded(page, "O lote reprovado sai inteiro: nenhum item dele entrará no acervo, nem os que não estão na amostra.");
        ScreenPattern.IsFolded(page, "O registro guarda quem revisou, o que foi achado, em qual item da amostra e quando.");
        Assert.DoesNotContain("class=\"notice", page, StringComparison.Ordinal);
        Assert.Equal(0, ScreenPattern.Panels(page));
        Assert.Contains("class=\"button button--danger\"", page, StringComparison.Ordinal);
    }
}
