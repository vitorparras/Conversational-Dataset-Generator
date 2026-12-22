using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Core.Annotation;
using Core.Annotation.Suggesting;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Persistence.Content;

namespace Core.Host.Tests.Annotating;

/// <summary>
/// The form of the annotation as the server renders it, before any route: the categories with their keys and definitions, the principal with the tie, the dimensions apart, the
/// suggestion as a mark only, and the refusal beside the group it is about, which takes the focus, with everything marked given back.
/// </summary>
public sealed class MarkingFormTests
{
    private static readonly Taxonomy Synthetic = new(
        "ensaio-1",
        [
            new("zqx-cat-a", "Categoria ZQX A", "Definição zqx a.", ["exemplo zqx um"], [], "1"),
            new("zqx-cat-a1", "Categoria ZQX A1", "Definição zqx a1.", [], [], "2", "zqx-cat-a"),
            new("zqx-cat-b", "Categoria ZQX B", "Definição zqx b.", [], ["exemplo zqx dois"], "3"),
        ],
        [
            new("zqx-eixo", "Eixo ZQX", [new("baixo", "Valor ZQX baixo"), new("alto", "Valor ZQX alto")]),
            new("zqx-outro", "Outro eixo ZQX", [new("sim", "Valor ZQX sim"), new("nao", "Valor ZQX não")]),
        ],
        [new("contexto-insuficiente", "Motivo ZQX do contexto"), new("fora-da-taxonomia", "Motivo ZQX de fora")]);

    private static readonly MarkingForm.Marked AllThree = new(["zqx-cat-a", "zqx-cat-a1", "zqx-cat-b"], "zqx-cat-b", new Dictionary<string, string> { ["zqx-eixo"] = "alto", ["zqx-outro"] = "sim" });

    [Fact]
    public async Task EachCategoryHasItsBoxItsKeyAndItsDefinition()
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura"));

        Assert.Equal(
            [("zqx-cat-a", "1"), ("zqx-cat-a1", "2"), ("zqx-cat-b", "3")],
            Boxes(page).Select(box => (box.Value, box.GetAttribute("aria-keyshortcuts")!)));
        Assert.All(Boxes(page), box => Assert.Equal(box.GetAttribute("data-shortcut"), box.Closest("label")!.QuerySelector("kbd")!.TextContent));
        Assert.Equal(
            ["Definição zqx a.", "Definição zqx a1. Subcategoria de Categoria ZQX A.", "Definição zqx b."],
            Boxes(page).Select(box => page.GetElementById(box.GetAttribute("aria-describedby")!)!.TextContent));
        Assert.Equal(2, page.QuerySelectorAll("details").Length);
        Assert.All(["exemplo zqx um", "exemplo zqx dois"], example => Assert.Contains(example, page.Body!.TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AxesAreSeparateFromCategories()
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura"));

        var dimensions = page.GetElementById(MarkingForm.DimensionsId)!;
        Assert.Equal(["Eixo ZQX", "Outro eixo ZQX"], dimensions.QuerySelectorAll("legend").Select(legend => legend.TextContent.Trim()));
        Assert.Equal(["baixo", "alto"], Radios(page, MarkingForm.AxisFieldOf("zqx-eixo")).Select(radio => radio.Value));
        Assert.Equal(["sim", "nao"], Radios(page, MarkingForm.AxisFieldOf("zqx-outro")).Select(radio => radio.Value));
        Assert.Equal(
            ["Valor ZQX baixo", "Valor ZQX alto", "Valor ZQX sim", "Valor ZQX não"],
            dimensions.QuerySelectorAll("input").Select(radio => radio.Closest("label")!.TextContent.Trim()));
        Assert.All(Boxes(page), box => Assert.Null(box.Closest($"#{MarkingForm.DimensionsId}")));
        Assert.All(dimensions.QuerySelectorAll("input"), value => Assert.StartsWith("eixo-", value.GetAttribute("name"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task EmptyAxisListShowsNoDimensions()
    {
        var page = await RenderAsync(new(7, Synthetic with { Axes = [] }, "zqx-abertura"));

        Assert.Null(page.GetElementById(MarkingForm.DimensionsId));
        Assert.DoesNotContain("Dimensões", page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Equal(3, Boxes(page).Count);
        Assert.NotNull(page.GetElementById("gravar"));
    }

    [Fact]
    public async Task TieIsAnOption()
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura"));

        var principals = Radios(page, MarkingForm.PrincipalField);
        Assert.Equal(["zqx-cat-a", "zqx-cat-a1", "zqx-cat-b", MarkingForm.Tie], principals.Select(radio => radio.Value));
        Assert.Contains("Empate entre as marcadas", principals[^1].Closest("label")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(MarkingForm.TieKey, principals[^1].GetAttribute("aria-keyshortcuts"));
        Assert.All(principals.SkipLast(1), radio => Assert.False(radio.HasAttribute("data-shortcut")));
    }

    [Fact]
    public async Task ReasonsForNotDecidingAreThoseOfTheVersionAndNoOther()
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura"));

        Assert.Equal(["contexto-insuficiente", "fora-da-taxonomia"], Radios(page, MarkingForm.ReasonField).Select(radio => radio.Value));
        Assert.Equal(["Motivo ZQX do contexto", "Motivo ZQX de fora"], Radios(page, MarkingForm.ReasonField).Select(radio => radio.Closest("label")!.TextContent.Trim()));
        Assert.False(Undecided(page).IsChecked);
    }

    [Fact]
    public async Task MissingReasonIsBesideItsGroupWhichTakesTheFocus()
    {
        var given = AllThree with { Undecided = true };

        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Given = given, Refused = MarkingForm.Problem.ReasonMissing });

        var error = Assert.Single(page.QuerySelectorAll(".field__error"));
        Assert.Equal("Escolha um motivo da lista.", error.TextContent);
        Assert.Equal(error.Id, error.Closest("fieldset")!.GetAttribute("aria-describedby"));
        var focused = Assert.IsAssignableFrom<IHtmlInputElement>(Assert.Single(page.QuerySelectorAll("[autofocus]")));
        Assert.Equal((MarkingForm.ReasonField, "contexto-insuficiente", "true"), (focused.Name, focused.Value, focused.GetAttribute("aria-invalid")));
        Assert.True(Undecided(page).IsChecked);
        Assert.Equal(3, Boxes(page).Count(box => box.IsChecked));
    }

    [Fact]
    public async Task ReasonIsSaidToBeRequired()
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Given = MarkingForm.Marked.Nothing with { Undecided = true } });

        Assert.Equal(MarkingForm.ReasonLegend, Radios(page, MarkingForm.ReasonField)[0].Closest("fieldset")!.QuerySelector("legend")!.TextContent.Trim());
        Assert.Contains("obrigatório", MarkingForm.ReasonLegend, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReasonChosenIsGivenBack()
    {
        var given = MarkingForm.Marked.Nothing with { Undecided = true, Reason = "fora-da-taxonomia" };

        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Given = given, Refused = MarkingForm.Problem.NotRecorded });

        Assert.True(Undecided(page).IsChecked);
        Assert.Equal("fora-da-taxonomia", Assert.Single(Radios(page, MarkingForm.ReasonField), radio => radio.IsChecked).Value);
    }

    [Fact]
    public async Task SuggestionIsMarkedNeverChecked()
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Suggestion = new Suggestion(["zqx-cat-a", "zqx-cat-b"], "zqx-cat-b") });

        Assert.Equal(
            ["zqx-cat-a", "zqx-cat-b"],
            Boxes(page).Where(box => box.Closest("label")!.TextContent.Contains(MarkingForm.Suggested, StringComparison.Ordinal)).Select(box => box.Value));
        Assert.Empty(page.QuerySelectorAll("input[checked]"));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task PageThatDidNotGetTheLastMarksSaysSo(bool awaited, int said)
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Awaited = awaited });

        Assert.Equal(said, page.QuerySelectorAll(".notice").Count(notice => notice.TextContent.Contains("As últimas marcas ainda não chegaram; recarregue.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task PageCarriesTheOpeningAndNothingOfTheLoad()
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Suggestion = new Suggestion(["zqx-cat-a"], "zqx-cat-a") });

        var hidden = Assert.Single(page.QuerySelectorAll<IHtmlInputElement>("input[type=hidden]"));
        Assert.Equal((MarkingForm.OpeningField, "zqx-abertura"), (hidden.Name, hidden.Value));
        Assert.Equal("/anotar/itens/7", page.QuerySelector("form")!.GetAttribute("action"));
    }

    [Theory]
    [InlineData(MarkingForm.Problem.NothingMarked, "categoria-erro", "Marque pelo menos uma categoria.", "categoria", "zqx-cat-a")]
    [InlineData(MarkingForm.Problem.PrincipalMissing, "principal-erro", "Escolha a principal, ou o empate entre as marcadas.", "principal", "zqx-cat-a")]
    [InlineData(MarkingForm.Problem.PrincipalOutside, "principal-erro", "A principal precisa ser uma das categorias marcadas.", "principal", "zqx-cat-a")]
    [InlineData(MarkingForm.Problem.TieOfOne, "principal-erro", "O empate pede pelo menos duas categorias marcadas.", "principal", "zqx-cat-a")]
    [InlineData(MarkingForm.Problem.AxisWithoutValue, "eixo-zqx-outro-erro", "Escolha um valor para Outro eixo ZQX.", "eixo-zqx-outro", "sim")]
    public async Task RefusalIsBesideItsGroupWhichTakesTheFocus(MarkingForm.Problem refused, string error, string said, string field, string value)
    {
        var given = new MarkingForm.Marked([], null, new Dictionary<string, string> { ["zqx-eixo"] = "alto" });

        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Given = given, Refused = refused });

        Assert.Equal(said, page.GetElementById(error)!.TextContent);
        Assert.Equal(error, page.GetElementById(error)!.Closest("fieldset")!.GetAttribute("aria-describedby"));
        Assert.Single(page.QuerySelectorAll(".field__error"));
        var focused = Assert.IsAssignableFrom<IHtmlInputElement>(Assert.Single(page.QuerySelectorAll("[autofocus]")));
        Assert.Equal((field, value, "true"), (focused.Name, focused.Value, focused.GetAttribute("aria-invalid")));
        Assert.Contains("Nada foi gravado: corrija o campo apontado.", page.QuerySelector(".notice--error")!.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(MarkingForm.Problem.Expired, "O formulário venceu e este envio não gravou nada.")]
    [InlineData(MarkingForm.Problem.NotRecorded, "A anotação não foi gravada.")]
    [InlineData(MarkingForm.Problem.Unfit, "não cabe na taxonomia em vigor")]
    [InlineData(MarkingForm.Problem.AnotherRecorded, MarkingForm.ItemRecorded)]
    [InlineData(MarkingForm.Problem.OtherPageMarked, "Nada foi gravado: chegaram marcas de outra página deste item; confira e grave de novo.")]
    public async Task RefusalOfNoGroupIsSaidAtTheTopWhichTakesTheFocus(MarkingForm.Problem refused, string said)
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Given = AllThree, Refused = refused });

        Assert.Contains(said, page.QuerySelector(".notice--error")!.TextContent, StringComparison.Ordinal);
        Assert.Empty(page.QuerySelectorAll(".field__error"));
        Assert.Equal("anotacao-titulo", Assert.Single(page.QuerySelectorAll("[autofocus]")).Id);
    }

    [Fact]
    public async Task AnnotationAnotherTabRecordedIsListedByItsLabelsAndTheOneSentStaysMarked()
    {
        var recorded = new AnnotationRow(2, 1, "zqx-versao", 7)
        {
            Categories = "zqx-cat-b",
            Principal = "zqx-cat-b",
            AxisValues = "zqx-eixo/alto",
            Scope = new(7, 7, false, 0),
        };

        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Given = AllThree, Refused = MarkingForm.Problem.AnotherRecorded, Recorded = recorded });

        Assert.Contains(MarkingForm.AnotherRecorded, page.QuerySelector(".notice--error")!.TextContent, StringComparison.Ordinal);
        var listed = page.GetElementById(KeptMarking.Id)!.TextContent;
        Assert.All(["Item 7", LabelOf("zqx-cat-b"), "Eixo ZQX", "O alvo inteiro"], said => Assert.Contains(said, listed, StringComparison.Ordinal));
        Assert.DoesNotContain(LabelOf("zqx-cat-a1"), listed, StringComparison.Ordinal);
        Assert.Equal(6, page.QuerySelectorAll("input[checked]").Length);
    }

    [Fact]
    public async Task UndecidedRecordedOfTheWholeMaterialIsListedByItsReason()
    {
        var reason = Synthetic.UndecidedReasons[0];
        var recorded = new AnnotationRow(2, 1, "zqx-versao", null) { BatchId = 3, UndecidedReason = reason.Id, Scope = new(null, null, null, 0) };

        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Given = AllThree, Refused = MarkingForm.Problem.AnotherRecorded, Recorded = recorded });

        var listed = page.GetElementById(KeptMarking.Id)!.TextContent;
        Assert.Contains("Material inteiro", listed, StringComparison.Ordinal);
        Assert.Contains(reason.Label, listed, StringComparison.Ordinal);
        Assert.DoesNotContain("Categorias", listed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusalGivesBackEverythingMarked()
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Given = AllThree, Refused = MarkingForm.Problem.NotRecorded });

        Assert.Equal(
            ["zqx-cat-a", "zqx-cat-a1", "zqx-cat-b", "zqx-cat-b", "alto", "sim"],
            page.QuerySelectorAll<IHtmlInputElement>("input[checked]").Select(marked => marked.Value));
    }

    [Theory]
    [InlineData("conversation", false, MarkingForm.ItemLevel, "Mensagem, item 7", "Conversa inteira")]
    [InlineData("document", true, MarkingForm.WholeLevel, "Seção, item 7", "Documento inteiro")]
    public async Task LevelIsOneChoiceWithTheItemMarkedUnlessTheWholeWas(string form, bool whole, string marked, string item, string material)
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Given = MarkingForm.Marked.Nothing with { Whole = whole } }, form);

        var levels = Radios(page, MarkingForm.LevelField);
        Assert.Equal([MarkingForm.ItemLevel, MarkingForm.WholeLevel], levels.Select(level => level.Value));
        Assert.Equal([item, material], levels.Select(level => level.Closest("label")!.TextContent.Trim()));
        Assert.Equal(marked, Assert.Single(levels, level => level.IsChecked).Value);
        Assert.Empty(Radios(await RenderAsync(new(7, Synthetic, "zqx-abertura")), MarkingForm.LevelField));
    }

    [Fact]
    public async Task ItemRecordedOffersOnlyTheWhole()
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura"), "conversation", wholeAlone: true);

        var level = Assert.Single(Radios(page, MarkingForm.LevelField));
        Assert.Equal((MarkingForm.WholeLevel, true), (level.Value, level.IsChecked));
    }

    [Theory]
    [InlineData(true, "Conversa inteira", MarkingForm.WholeLevel)]
    [InlineData(false, "Mensagem, item 7", MarkingForm.ItemLevel)]
    public async Task MarksAtTheOtherLevelAreNamedAndLedTo(bool apart, string named, string level)
    {
        var page = await RenderAsync(new(7, Synthetic, "zqx-abertura") { Apart = apart }, "conversation");

        var link = page.GetElementById(MarkingForm.ApartId)!;
        Assert.Equal($"{ScreenPaths.MarkingItemOf(7)}?{MarkingForm.LevelField}={level}", link.GetAttribute("href"));
        Assert.Contains($"em “{named}”", link.Closest("[role=status]")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutMarksAtTheOtherLevelNothingIsSaidOfIt() =>
        Assert.Null((await RenderAsync(new(7, Synthetic, "zqx-abertura"), "conversation")).GetElementById(MarkingForm.ApartId));

    [Fact]
    public async Task ItemRecordedIsNotLedBackToTheMarksOfTheMessage() =>
        Assert.Null((await RenderAsync(new(7, Synthetic, "zqx-abertura") { Apart = false }, "conversation", wholeAlone: true)).GetElementById(MarkingForm.ApartId));

    [Fact]
    public async Task DomainWithoutTaxonomyOffersNothingToSend()
    {
        var page = await RenderAsync(null);

        Assert.Contains(MarkingForm.NothingInForce, page.Body!.TextContent, StringComparison.Ordinal);
        Assert.Empty(page.QuerySelectorAll("form, input, button"));
    }

    private static string LabelOf(string category) => Synthetic.Categories.Single(one => one.Id == category).Label;

    private static List<IHtmlInputElement> Boxes(IHtmlDocument page) => [.. page.QuerySelectorAll<IHtmlInputElement>($"input[type=checkbox][name={MarkingForm.ChoiceField}]")];

    private static IHtmlInputElement Undecided(IHtmlDocument page) => Assert.IsAssignableFrom<IHtmlInputElement>(page.GetElementById(MarkingForm.UndecidedField));

    private static List<IHtmlInputElement> Radios(IHtmlDocument page, string field) => [.. page.QuerySelectorAll<IHtmlInputElement>($"input[type=radio][name={field}]")];

    private static Task<IHtmlDocument> RenderAsync(MarkingForm.View? shown, string? wholeOf = null, bool wholeAlone = false) =>
        ScreenPattern.DocumentAsync(typeof(MarkingForm), new Dictionary<string, object?>
        {
            [nameof(MarkingForm.Shown)] = shown,
            [nameof(MarkingForm.WholeOf)] = wholeOf,
            [nameof(MarkingForm.WholeAlone)] = wholeAlone,
        });
}
