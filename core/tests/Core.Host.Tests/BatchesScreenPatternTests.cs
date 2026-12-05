using Core.Host.Screens;
using Core.Persistence.Ingestion;

namespace Core.Host.Tests;

/// <summary>
/// The list of batches in the pattern of decision 0058 (issue 871): no explaining paragraph under the title, what the list holds folded under "Como funciona", and the folded filter as the
/// one box, never followed by another.
/// </summary>
public sealed class BatchesScreenPatternTests
{
    private static readonly BatchesScreen.Row Row = new(43, "zqx-dominio", BatchState.Accepted, null, "zqx-ana", new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero), null);

    [Fact]
    public async Task TheListHasNoLeadAndOnlyTheFilterIsABox()
    {
        var page = await ScreenPattern.RenderAsync(typeof(BatchesScreen), new Dictionary<string, object?> { ["Rows"] = new[] { Row }, ["Granted"] = true });

        ScreenPattern.HasNoLead(page);
        ScreenPattern.IsFolded(page, "A lista traz todos os domínios que você alcança, qualquer que seja o domínio de trabalho escolhido no cabeçalho.");
        ScreenPattern.IsFolded(page, "Nenhum texto do material aparece aqui.");
        Assert.Equal(1, ScreenPattern.Panels(page));
        Assert.Contains("<details id=\"filtro\" class=\"panel filter-box\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutAGrantThePageHasNoLeadAndNoBox()
    {
        var page = await ScreenPattern.RenderAsync(typeof(BatchesScreen), new Dictionary<string, object?> { ["Rows"] = Array.Empty<BatchesScreen.Row>() });

        ScreenPattern.HasNoLead(page);
        Assert.Equal(0, ScreenPattern.Panels(page));
        Assert.Contains("<section aria-labelledby=\"lotes-titulo\">", page, StringComparison.Ordinal);
    }
}
