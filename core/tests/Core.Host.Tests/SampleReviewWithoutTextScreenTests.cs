using System.Net;
using Core.Host.Screens;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests;

/// <summary>
/// The review of a sample with an item without the pseudonymized text (issue 946, points 2 and 7), rendered as the server renders it: the item is marked so, no item after it offers the
/// mark and the approval is never offered; the first such item offers the refusal of the batch once the review reached it, beside the finding of personal data; and a refused batch says
/// who refused it, when, at which item and that the file must be sent again.
/// </summary>
public sealed class SampleReviewWithoutTextScreenTests
{
    private const string Action = "/lotes/7/revisao";

    private const string Refusal = "Recusar: item sem pseudonimizado";

    private const string NoApproval = "A amostra tem item sem texto pseudonimizado, e o lote só sai da revisão reprovado ou recusado.";

    private static readonly DateTimeOffset At = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AnItemReviewedThatLostItsTextHidesTheMarkOfTheNextAndTheApprovalAndOffersTheRefusal()
    {
        var page = await ReviewAsync(Sample(reviewed: 1, withoutText: [1]));

        Assert.DoesNotContain("/revisado\"", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{Action}/itens/1/sem-pseudonimizado\"", page, StringComparison.Ordinal);
        Assert.Equal(1, page.Split(Refusal).Length - 1);
        Assert.Equal(1, page.Split("Sem pseudonimizado</span>").Length - 1);
        Assert.Equal((true, false), (ItemOf(page, 1).Contains("mark--bad", StringComparison.Ordinal), ItemOf(page, 2).Contains("mark--bad", StringComparison.Ordinal)));
        Assert.Contains($"href=\"{Action}/itens/1/achado\"", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{Action}/itens/2/achado\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain($"{Action}/aprovar", page, StringComparison.Ordinal);
        Assert.Contains("Aprovar não é possível.", page, StringComparison.Ordinal);
        Assert.Contains(NoApproval, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryPlaceMarkedWithAnItemWithoutTextStillOffersNoApproval()
    {
        var page = await ReviewAsync(Sample(reviewed: 3, withoutText: [2]));

        Assert.DoesNotContain($"{Action}/aprovar", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Aprovar o lote", page, StringComparison.Ordinal);
        Assert.Contains(NoApproval, page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{Action}/itens/2/sem-pseudonimizado\"", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFirstItemOfTheSampleWithoutTextOffersTheRefusalBesideTheFindingAtOnce()
    {
        var page = await ReviewAsync(Sample(reviewed: 0, withoutText: [1]));

        Assert.Contains($"href=\"{Action}/itens/1/sem-pseudonimizado\"", page, StringComparison.Ordinal);
        Assert.Contains($"href=\"{Action}/itens/1/achado\"", page, StringComparison.Ordinal);
        Assert.Contains("Achei dado pessoal, credencial ou segredo", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyTheFirstItemWithoutTextOffersTheRefusal()
    {
        var page = await ReviewAsync(Sample(reviewed: 1, withoutText: [1, 2]));

        Assert.Equal(1, page.Split(Refusal).Length - 1);
        Assert.Contains($"{Action}/itens/1/sem-pseudonimizado", page, StringComparison.Ordinal);
        Assert.DoesNotContain($"{Action}/itens/2/sem-pseudonimizado", page, StringComparison.Ordinal);
        Assert.Equal(2, page.Split("Sem pseudonimizado</span>").Length - 1);
    }

    [Fact]
    public async Task AnItemWithoutTextTheReviewDidNotReachOffersNoRefusalYetAndLetsTheItemsBeforeItBeMarked()
    {
        var page = await ReviewAsync(Sample(reviewed: 0, withoutText: [3]));

        Assert.DoesNotContain("sem-pseudonimizado", page, StringComparison.Ordinal);
        Assert.DoesNotContain(Refusal, page, StringComparison.Ordinal);
        Assert.Contains($"action=\"{Action}/itens/1/revisado\"", page, StringComparison.Ordinal);
        Assert.Equal(1, page.Split("Sem pseudonimizado</span>").Length - 1);
        Assert.Contains(NoApproval, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefusedBatchSaysWhoWhenAtWhichItemAndThatTheFileMustBeSentAgainAndOffersNothingToDo()
    {
        var page = await ReviewAsync(Sample(reviewed: 1, withoutText: []) with
        {
            Rejected = new("zqx-curadora", At, 2, "sem_pseudonimizado") { Refused = true },
        });

        Assert.Contains("Lote recusado por zqx-curadora em", page, StringComparison.Ordinal);
        Assert.Contains(
            ": o item 2 da amostra não tinha texto pseudonimizado. Nenhum item dele entrará no acervo; o arquivo precisa ser reenviado.", page, StringComparison.Ordinal);
        Assert.Contains("O lote já foi recusado.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("reprovado", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Achado registrado", page, StringComparison.Ordinal);
        Assert.DoesNotContain("sem_pseudonimizado", page, StringComparison.Ordinal);
        Assert.DoesNotContain("/sem-pseudonimizado", page, StringComparison.Ordinal);
        Assert.DoesNotContain("/achado", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARejectionForPersonalDataIsStillSaidAsAFinding()
    {
        var page = await ReviewAsync(Sample(reviewed: 1, withoutText: []) with { Rejected = new("zqx-curadora", At, 2, "documento") });

        Assert.Contains("Lote reprovado por zqx-curadora em", page, StringComparison.Ordinal);
        Assert.Contains("O lote já foi reprovado.", page, StringComparison.Ordinal);
        Assert.DoesNotContain("recusado", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheConfirmationOfTheRefusalAsksNoKindAndOffersToGoBackWithoutRefusing()
    {
        var page = await RenderAsync(typeof(SampleRefuseScreen), new Dictionary<string, object?>
        {
            ["Batch"] = 7L,
            ["Position"] = 2,
            ["Action"] = $"{Action}/itens/2/sem-pseudonimizado",
            ["Back"] = Action,
        });

        Assert.Contains("Recusar o lote 7", page, StringComparison.Ordinal);
        Assert.Contains("O item 2 da amostra não tem texto pseudonimizado", page, StringComparison.Ordinal);
        Assert.Contains($"action=\"{Action}/itens/2/sem-pseudonimizado\"", page, StringComparison.Ordinal);
        Assert.Contains("Voltar à amostra sem recusar", page, StringComparison.Ordinal);
        Assert.DoesNotContain("type=\"radio\"", page, StringComparison.Ordinal);
    }

    /// <summary>What the page shows of the item at the place, up to the end of its panel.</summary>
    private static string ItemOf(string page, int place) => page.Split($"<section aria-labelledby=\"item-{place}-titulo\"")[1].Split("</section>")[0];

    private static SampleReviewScreen.Drawn Sample(int reviewed, int[] withoutText) => new(
        7,
        "zqx-dominio",
        3,
        [.. Enumerable.Range(1, 3).Select(place => new SampleReviewScreen.Item(place, withoutText.Contains(place) ? null : $"zqx-texto-{place}", Reviewed: reviewed >= place))],
        null);

    private static Task<string> ReviewAsync(SampleReviewScreen.Drawn sample) =>
        RenderAsync(typeof(SampleReviewScreen), new Dictionary<string, object?> { ["Sample"] = sample, ["Action"] = Action });

    private static async Task<string> RenderAsync(Type screen, IDictionary<string, object?> given)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync(screen, ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
