using System.Net;
using Core.Host.Screens;
using Core.Persistence.Ingestion;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests;

/// <summary>
/// The review of a sample with a withheld item, one not cleared for the version of the sanitizer it holds, rendered as the server renders it: the item is named withheld, never without the
/// pseudonymized text, and shows no text; the first one offers only the refusal of the batch at the withheld item once the review reached it, no finding and no refusal of an item without the
/// text; the approval is never offered; the mark of a step refused at a withheld item says to refuse the batch there; and a batch refused so says the item was withheld.
/// </summary>
public sealed class SampleReviewWithheldScreenTests
{
    private const string Action = "/lotes/7/revisao";

    private const string Refusal = "Recusar o lote: item retido";

    private const string NotCleared = "O texto deste item não foi liberado para a versão vigente do sanitizador e não é mostrado.";

    private static readonly DateTimeOffset At = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TheWithheldItemIsNamedWithheldSaysItsTextWasNotClearedAndIsNeverSaidWithoutThePseudonymizedText()
    {
        var page = await ReviewAsync(Sample(reviewed: 1, withheld: [2]));

        Assert.Equal(1, page.Split("Item retido</span>").Length - 1);
        Assert.Contains(NotCleared, page, StringComparison.Ordinal);
        Assert.DoesNotContain("Sem pseudonimizado", page, StringComparison.Ordinal);
        Assert.DoesNotContain(SampleTexts.Absent, page, StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-texto-2", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFirstWithheldItemTheReviewReachedOffersOnlyTheRefusalAtTheWithheldItem()
    {
        var page = await ReviewAsync(Sample(reviewed: 1, withheld: [2]));

        Assert.Contains($"href=\"{Action}/itens/2/retido\"", page, StringComparison.Ordinal);
        Assert.Equal(1, page.Split(Refusal).Length - 1);
        Assert.DoesNotContain($"{Action}/itens/2/achado", page, StringComparison.Ordinal);
        Assert.DoesNotContain("sem-pseudonimizado", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Recusar: item sem pseudonimizado", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{Action}/itens/1/achado\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWithheldItemHidesTheMarkOfTheItemsAfterItAndTheApprovalEvenWhenEveryPlaceWasMarked()
    {
        var marking = await ReviewAsync(Sample(reviewed: 1, withheld: [2]));
        var marked = await ReviewAsync(Sample(reviewed: 3, withheld: [2]));

        Assert.DoesNotContain("/revisado\"", marking, StringComparison.Ordinal);
        Assert.DoesNotContain($"{Action}/aprovar", marking, StringComparison.Ordinal);
        Assert.DoesNotContain($"{Action}/aprovar", marked, StringComparison.Ordinal);
        Assert.Contains("Aprovar não é possível.", marked, StringComparison.Ordinal);
        Assert.Contains("A amostra tem item retido, e o lote só sai da revisão reprovado ou recusado.", marked, StringComparison.Ordinal);
        Assert.Contains($"href=\"{Action}/itens/2/retido\"", marked, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyTheFirstWithheldItemOffersTheRefusal()
    {
        var page = await ReviewAsync(Sample(reviewed: 2, withheld: [1, 2]));

        Assert.Equal(1, page.Split(Refusal).Length - 1);
        Assert.Contains($"href=\"{Action}/itens/1/retido\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain($"{Action}/itens/2/retido", page, StringComparison.Ordinal);
        Assert.Equal(2, page.Split("Item retido</span>").Length - 1);
    }

    [Fact]
    public async Task AWithheldItemTheReviewDidNotReachOffersNoRefusalYetAndLetsTheItemsBeforeItBeMarked()
    {
        var page = await ReviewAsync(Sample(reviewed: 0, withheld: [3]));

        Assert.DoesNotContain("/retido", page, StringComparison.Ordinal);
        Assert.DoesNotContain(Refusal, page, StringComparison.Ordinal);
        Assert.Contains($"action=\"{Action}/itens/1/revisado\"", page, StringComparison.Ordinal);
        Assert.Equal(1, page.Split("Item retido</span>").Length - 1);
    }

    [Fact]
    public async Task TheMarkOfAStepRefusedAtAWithheldItemSaysToRefuseTheBatchThereAsAnError()
    {
        var page = await ReviewAsync(Sample(reviewed: 1, withheld: [2]), SampleReviewScreen.WithheldMark);

        Assert.Contains("O item está retido: recuse o lote pelo item retido.", page, StringComparison.Ordinal);
        Assert.Contains("notice--error", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABatchRefusedAtAWithheldItemSaysTheItemWasWithheldAndNeverAFindingOrAnItemWithoutTheText()
    {
        var page = await ReviewAsync(Sample(reviewed: 1, withheld: []) with
        {
            Rejected = new("zqx-curadora", At, 2, SampleRefusals.WithheldFinding) { Refused = true },
        });

        Assert.Contains("Lote recusado por zqx-curadora em", page, StringComparison.Ordinal);
        Assert.Contains(
            ": o item 2 da amostra estava retido, sem texto liberado para a versão vigente do sanitizador. Nenhum item dele entrará no acervo; o arquivo precisa ser reenviado.",
            page,
            StringComparison.Ordinal);
        Assert.Contains("O lote já foi recusado.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("não tinha texto pseudonimizado", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Achado registrado", page, StringComparison.Ordinal);
        Assert.DoesNotContain(SampleRefusals.WithheldFinding, page, StringComparison.Ordinal);
        Assert.DoesNotContain("/retido", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheConfirmationAtTheWithheldItemWarnsThatTheWholeBatchIsDiscardedAndMustBeSentAgain()
    {
        var page = await RenderAsync(typeof(SampleRefuseScreen), new Dictionary<string, object?>
        {
            ["Batch"] = 7L,
            ["Position"] = 2,
            ["Action"] = $"{Action}/itens/2/retido",
            ["Back"] = Action,
            ["Withheld"] = true,
        });

        Assert.Contains("Recusar o lote 7", page, StringComparison.Ordinal);
        Assert.Contains("O item 2 da amostra está retido", page, StringComparison.Ordinal);
        Assert.Contains("O lote inteiro é descartado, com todo o material enviado, e precisa ser reenviado.", page, StringComparison.Ordinal);
        Assert.Contains($"action=\"{Action}/itens/2/retido\"", page, StringComparison.Ordinal);
        Assert.Contains("Voltar à amostra sem recusar", page, StringComparison.Ordinal);
        Assert.DoesNotContain("não tem texto pseudonimizado", page, StringComparison.Ordinal);
        Assert.DoesNotContain("type=\"radio\"", page, StringComparison.Ordinal);
    }

    private static SampleReviewScreen.Drawn Sample(int reviewed, int[] withheld) => new(
        7,
        "zqx-dominio",
        3,
        [
            .. Enumerable.Range(1, 3).Select(place => new SampleReviewScreen.Item(place, withheld.Contains(place) ? null : $"zqx-texto-{place}", Reviewed: reviewed >= place)
            {
                Withheld = withheld.Contains(place),
            }),
        ],
        null);

    private static Task<string> ReviewAsync(SampleReviewScreen.Drawn sample, string? result = null) =>
        RenderAsync(typeof(SampleReviewScreen), new Dictionary<string, object?> { ["Sample"] = sample, ["Action"] = Action, ["Result"] = result });

    private static async Task<string> RenderAsync(Type screen, IDictionary<string, object?> given)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync(screen, ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
