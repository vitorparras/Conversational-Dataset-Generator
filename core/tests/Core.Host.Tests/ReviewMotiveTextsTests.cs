using System.Net;
using Core.Host.Screens;
using Core.Persistence.Ingestion;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests;

/// <summary>
/// The motives the review by sample writes on a batch it rejects (issue 946), in words of their own in the list of batches and in the detail of a batch: the finding of personal data and
/// the refusal at an item without the pseudonymized text or at a withheld item, each said whole and never by the code the database holds, and neither said as another motive is.
/// </summary>
public sealed class ReviewMotiveTextsTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);

    private static readonly (string Motive, string Words)[] Texts =
    [
        ("review_found_personal_data", "A revisão da amostra achou dado pessoal, credencial ou segredo e reprovou o lote. Nenhum item dele entrará no acervo."),
        ("sample_item_not_pseudonymized", "A amostra tinha item sem texto pseudonimizado, e a revisão recusou o lote. O arquivo precisa ser reenviado."),
        ("sample_item_withheld", "A amostra tinha item retido, sem texto liberado para a versão vigente do sanitizador, e a revisão recusou o lote. O arquivo precisa ser reenviado."),
        ("submission_interrupted", "Envio interrompido: a gravação parou no meio, e o lote guardava só parte do material. Nenhum item dele entrará no acervo. Envie o arquivo de novo."),
    ];

    public static TheoryData<string, string> Said() => [.. Texts];

    [Theory]
    [MemberData(nameof(Said))]
    public async Task TheListSaysTheMotiveInItsWordsAndNeverItsCode(string motive, string words)
    {
        var page = await RenderAsync(typeof(BatchesScreen), new Dictionary<string, object?>
        {
            ["Rows"] = new BatchesScreen.Row[] { new(42, "zqx-dominio-a", BatchState.Rejected, motive, "zqx-zqb", At, null) },
            ["Granted"] = true,
        });

        Assert.Contains($"<p>{words}</p>", page, StringComparison.Ordinal);
        Assert.DoesNotContain(motive, page, StringComparison.Ordinal);
        Assert.DoesNotContain("Motivo registrado:", page, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Said))]
    public async Task TheDetailSaysTheMotiveInItsWordsAndNeverItsCode(string motive, string words)
    {
        var page = await RenderAsync(typeof(BatchDetailScreen), new Dictionary<string, object?>
        {
            ["Batch"] = new BatchDetailScreen.Detail(8, "zqx-dominio-a", BatchState.Rejected, motive, "zqx-zqb", At, OriginDeclared: false),
            ["ListAddress"] = "/lotes?estado=rejeitados",
        });

        Assert.Contains(words, page, StringComparison.Ordinal);
        Assert.DoesNotContain(motive, page, StringComparison.Ordinal);
        Assert.DoesNotContain("Motivo registrado:", page, StringComparison.Ordinal);
    }

    [Fact]
    public void NoMotiveOfTheReviewSharesItsWordsWithAnotherMotive()
    {
        var said = BatchesScreenTests.AllMotives().Concat(Texts.Select(text => text.Motive)).Select(BatchTexts.MotiveOf).ToList();

        Assert.Equal(said.Count, said.Distinct(StringComparer.Ordinal).Count());
    }

    private static async Task<string> RenderAsync(Type screen, IDictionary<string, object?> given)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync(screen, ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
