using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.Ingestion;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests;

/// <summary>
/// The pieces of the detail of a batch (#609), rendered as the server renders them, before any route: the counts by form, by destination of a passage and by replica (CA-1), the earlier
/// batch that recognized a resubmission (CA-2), the loss declared when the form was accommodated (CA-3), and nothing of the material, which the model has no place for (CA-4); and,
/// since #842, the version of the steps that sanitized the batch with the counts of each step, never a position of the trail.
/// </summary>
public sealed class BatchDetailScreenTests
{
    private const string WithheldNote = "O item retido não foi liberado para a versão que guarda: a revisão não mostra o texto dele, e o lote com ele na amostra só sai pela recusa no item retido.";

    private static readonly DateTimeOffset At = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);

    /// <summary>A synthetic digest in the form of the version of the steps, which is a digest and never a word of the material.</summary>
    private static readonly string Version = string.Concat(Enumerable.Repeat("0a", 32));

    private static readonly BatchDetailScreen.Detail Accepted = new(7, "zqx-dominio-a", BatchState.Accepted, null, "zqx-zqa", At, OriginDeclared: true)
    {
        Forms = [new("conversation", 12), new("comment", 1)],
        Destinations = [new("remove", 4), new("pseudonymize", 9)],
        Replicas = new BatchDetailScreen.ReplicaCount(3, 1),
    };

    private static readonly BatchDetailScreen.Detail Sanitized = Accepted with
    {
        StepsVersion = Version,
        Steps = [new("destinos", 6, 3), new("zqx", 0, 0)],
    };

    [Fact]
    public async Task Ca1TheDetailCountsTheItemsByFormThePassagesByDestinationAndTheReplicas()
    {
        var page = await RenderAsync(Accepted);

        Assert.Matches(Fact("Conversa", "12 itens"), page);
        Assert.Matches(Fact("Comentário", "1 item"), page);
        Assert.Matches(Fact("Removidos", "4 trechos"), page);
        Assert.Matches(Fact("Pseudonimizados", "9 trechos"), page);
        Assert.Matches(Fact("Preservados", "0 trechos"), page);
        Assert.Matches(Fact("Mensagens marcadas como réplica", "3"), page);
        Assert.Matches(Fact("Primeiras ocorrências desse conteúdo", "1"), page);
    }

    [Fact]
    public async Task Ca2AResubmissionSaysWhichEarlierBatchRecognizedItWithAWayToIt()
    {
        var page = await RenderAsync(Accepted with { Recognized = new BatchDetailScreen.Recognition(3, "/lotes/3") });
        var fresh = await RenderAsync(Accepted);

        Assert.Contains("Reconhecido como reenvio do material do <a href=\"/lotes/3\">lote 3</a>.", page, StringComparison.Ordinal);
        Assert.Contains("Não é reenvio de um lote anterior.", fresh, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ca3AnAccommodationShowsTheFormsAndEveryLossDeclared()
    {
        var page = await RenderAsync(Accepted with { Accommodation = new BatchDetailScreen.Accommodated("conversation", "document", 12, ["author", "instant"]) });
        var plain = await RenderAsync(Accepted);

        Assert.Contains("Perda declarada", page, StringComparison.Ordinal);
        Assert.Contains("O material veio como uma conversa e foi acomodado como um documento, em 12 itens.", page, StringComparison.Ordinal);
        Assert.Contains(BatchDetailTexts.LossOf("author"), page, StringComparison.Ordinal);
        Assert.Contains(BatchDetailTexts.LossOf("instant"), page, StringComparison.Ordinal);
        Assert.DoesNotContain("Perda declarada", plain, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("author")]
    [InlineData("instant")]
    [InlineData("replies_to")]
    [InlineData("passages")]
    [InlineData("thread")]
    public void EveryLossOfTheSetHasItsOwnWordsAndNoneIsSaidByItsCode(string code)
    {
        var words = BatchDetailTexts.LossOf(code);

        Assert.DoesNotMatch(new Regex($@"\b{Regex.Escape(code)}\b", RegexOptions.None, TimeSpan.FromSeconds(1)), words);
        Assert.DoesNotContain("Perda registrada", words, StringComparison.Ordinal);
    }

    [Fact]
    public void ACodeTheScreenDoesNotKnowIsSaidByItsNameNeverAsAnError()
    {
        Assert.Equal("Perda registrada: zqx.", BatchDetailTexts.LossOf("zqx"));
        Assert.Equal("Forma zqx", BatchDetailTexts.FormNameOf("zqx"));
        Assert.Equal("Passo zqx", BatchDetailTexts.StepOf("zqx"));
    }

    [Fact]
    public async Task BatchScreenShowsTheVersionAndTheCountsByStep()
    {
        var page = await RenderAsync(Sanitized);
        var before = await RenderAsync(Accepted);

        Assert.Matches(Fact("Versão da lista de passos", Version), page);
        Assert.Contains("Cada linha é um passo, na ordem em que rodou", page, StringComparison.Ordinal);
        Assert.Matches(Row("1. Aplicação dos destinos", "6", "3"), page);
        Assert.Matches(Row("2. Passo zqx", "0", "0"), page);
        Assert.DoesNotContain("lote-sanitizacao", before, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchScreenShowsTheRepairAndArtifactCounts()
    {
        var page = await RenderAsync(Accepted with
        {
            StepsVersion = Version,
            Steps = [new("codificacao", 6, 4), new("artefatos", 11, 9), new("destinos", 7, 5)],
        });

        Assert.Matches(Row("1. Reparo da codificação", "6", "4"), page);
        Assert.Matches(Row("2. Retirada do artefato de formato", "11", "9"), page);
        Assert.Matches(Row("3. Aplicação dos destinos", "7", "5"), page);
    }

    [Fact]
    public async Task BatchScreenShowsTheIdentifierAndDateCounts()
    {
        var page = await RenderAsync(Accepted with
        {
            StepsVersion = Version,
            Steps = [new("codificacao", 6, 4), new("artefatos", 11, 9), new("identificadores", 2, 2), new("datas", 3, 1), new("destinos", 7, 5)],
        });

        Assert.Matches(Row("3. Remoção do identificador estruturado", "2", "2"), page);
        Assert.Matches(Row("4. Troca da data escrita", "3", "1"), page);
        Assert.Matches(Row("5. Aplicação dos destinos", "7", "5"), page);
    }

    [Fact]
    public async Task BatchScreenShowsHowManyItemsAreSanitizedOfTheItemsOfTheBatch()
    {
        var page = await RenderAsync(Sanitized with { VersionedItems = 3, Items = 4 });

        Assert.Matches(Fact("Itens sanitizados", "3 de 4"), page);
    }

    [Fact]
    public async Task BatchScreenShowsHowManyItemsAreWithheldAndWhyTheReviewShowsNoTextOfThem()
    {
        var page = await RenderAsync(Sanitized with { VersionedItems = 3, Items = 3, WithheldItems = 2 });

        Assert.Matches(Fact("Itens retidos", "2"), page);
        Assert.Contains(WithheldNote, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchScreenShowsASingleWithheldItem()
    {
        var page = await RenderAsync(Sanitized with { VersionedItems = 3, Items = 3, WithheldItems = 1 });

        Assert.Matches(Fact("Itens retidos", "1"), page);
        Assert.Contains(WithheldNote, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchScreenSaysNothingOfWithheldItemsWhenNoneIs()
    {
        var page = await RenderAsync(Sanitized with { VersionedItems = 3, Items = 3 });

        Assert.DoesNotContain("Itens retidos", page, StringComparison.Ordinal);
        Assert.DoesNotContain(WithheldNote, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchScreenShowsWhatEachStepLeftUntreated()
    {
        var page = await RenderAsync(Sanitized with { Steps = [new("destinos", 6, 3) { Untreated = 2 }, new("zqx", 0, 0)] });

        Assert.Matches(@"<th[^>]*>\s*Não tratados\s*</th>", page);
        Assert.Matches(Row("1. Aplicação dos destinos", "6", "3", "2"), page);
        Assert.Matches(Row("2. Passo zqx", "0", "0", "0"), page);
    }

    [Fact]
    public async Task BatchScreenShowsNoPositionOfTheTrail()
    {
        var page = await RenderAsync(Sanitized);

        Assert.Contains("O rastro com as posições de cada edição fica cifrado e não vem a esta tela", page, StringComparison.Ordinal);
        Assert.Equal(["Step", "Edits", "Items", "Untreated"], typeof(BatchDetailScreen.StepCount).GetProperties().Select(property => property.Name));
        Assert.Equal(["Name", "Edits", "Items", "Untreated"], typeof(BatchStepCount).GetProperties().Select(property => property.Name));
        Assert.DoesNotContain(typeof(BatchDetailScreen.Detail).GetProperties(), property => property.Name.Contains("Trail", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BatchScreenShowsMarkerCountsByKindAndNoText()
    {
        var page = await RenderAsync(Accepted with { Markers = [new("author", 5, 40), new("zqx", 1, 1), new("place", 4, 9), new("person", 12, 31), new("organization", 3, 7)] });
        var onlyAuthors = await RenderAsync(Accepted with { Markers = [new("author", 2, 6)] });
        var plain = await RenderAsync(Accepted);

        const string Then = @"[\s\S]*";
        var inOrder = string.Join(Then, Row("Pessoa", "12", "31"), Row("Lugar", "4", "9"), Row("Organização", "3", "7"), Row("Autor de mensagem", "5", "40"), Row("Tipo zqx", "1", "1"));
        Assert.Matches(inOrder, page);
        Assert.Contains("Marcadores por tipo, só números", page, StringComparison.Ordinal);
        Assert.Equal((false, true), (page.Contains(BatchDetailTexts.OnlyAuthors, StringComparison.Ordinal), onlyAuthors.Contains(BatchDetailTexts.OnlyAuthors, StringComparison.Ordinal)));
        Assert.DoesNotContain("lote-pseudonimizacao", plain, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARejectedBatchHasNoItemSaysWhyAndKeepsItsMotive()
    {
        var page = await RenderAsync(new BatchDetailScreen.Detail(8, "zqx-dominio-a", BatchState.Rejected, "no_units", "zqx-zqb", At, OriginDeclared: false));

        Assert.Contains("Nenhum item neste lote.", page, StringComparison.Ordinal);
        Assert.Contains(BatchTexts.MotiveOf("no_units"), page, StringComparison.Ordinal);
        Assert.Contains("Desconhecida, como declarado no envio", page, StringComparison.Ordinal);
        Assert.Contains(BatchDetailTexts.NotCounted, page, StringComparison.Ordinal);
        Assert.DoesNotMatch(Fact("Removidos", "0 trechos"), page);
    }

    [Fact]
    public async Task Ca4TheDetailShowsNoWordOfTheMaterialOnlyItsCountsAndAWayBackToTheList()
    {
        var page = await RenderAsync(Accepted);

        Assert.Contains("Nenhum texto do material aparece aqui.", page, StringComparison.Ordinal);
        Assert.Contains("href=\"/lotes?estado=aceitos\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<textarea", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<input", page, StringComparison.Ordinal);
    }

    [Fact]
    public void Ca4NothingTheDetailTakesCanHoldAWordOfTheMaterialEveryTextIsAClosedListOfNamesCodesAndAnAddress()
    {
        var types = new[]
        {
            typeof(BatchDetailScreen.Detail), typeof(BatchDetailScreen.FormCount), typeof(BatchDetailScreen.DestinationCount), typeof(BatchDetailScreen.ReplicaCount),
            typeof(BatchDetailScreen.Recognition), typeof(BatchDetailScreen.Accommodated), typeof(BatchDetailScreen.StepCount), typeof(BatchDetailScreen.MarkerCount),
        };

        var texts = types.SelectMany(type => type.GetProperties().Where(property => Holds(property.PropertyType)).Select(property => $"{type.Name}.{property.Name}"));

        Assert.Equal(
            [
                "Detail.Domain", "Detail.Motive", "Detail.SubmittedBy", "Detail.Warning", "Detail.StepsVersion", "FormCount.Form", "DestinationCount.Destination", "Recognition.Address",
                "Accommodated.Source", "Accommodated.Into", "Accommodated.Losses", "StepCount.Step", "MarkerCount.Kind",
            ],
            texts);
    }

    /// <summary>Whether a property can carry text: a string, or a collection of strings, such as the codes of the losses.</summary>
    private static bool Holds(Type type) =>
        type == typeof(string) || (type.IsAssignableTo(typeof(System.Collections.IEnumerable)) && Array.Exists(type.GetGenericArguments(), Holds));

    private static string Row(string step, params string[] cells) =>
        $@"<th[^>]*>\s*{Regex.Escape(step)}\s*</th>" + string.Concat(cells.Select(cell => $@"\s*<td[^>]*>\s*{Regex.Escape(cell)}\s*</td>"));

    private static string Fact(string term, string value) => $@"<dt>\s*{Regex.Escape(term)}\s*</dt>\s*<dd>\s*{Regex.Escape(value)}\s*</dd>";

    private static async Task<string> RenderAsync(BatchDetailScreen.Detail batch)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var given = new Dictionary<string, object?> { ["Batch"] = batch, ["ListAddress"] = "/lotes?estado=aceitos" };
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<BatchDetailScreen>(ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
