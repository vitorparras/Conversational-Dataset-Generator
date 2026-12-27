using System.Text.Json.Nodes;
using Core.Export.Writing;
using Core.Ingestion.Contracts.Sanitizing;
using static Core.Export.Tests.Writing.DatasetCase;

namespace Core.Export.Tests.Writing;

/// <summary>What the sheet says, and that it says nothing the other files do not show.</summary>
public sealed class DatasetSheetTests
{
    private static readonly string Sheet = Of(Content);

    [Theory]
    [InlineData("- Domínio: `\"zqx-dominio\"`")]
    [InlineData("- Taxonomia: `\"ensaio-1\"`")]
    [InlineData("- Itens: 3")]
    [InlineData("- Leituras: 4")]
    [InlineData("- Leituras de itens não decidíveis, que saem sem o texto: 2")]
    [InlineData("- Arbitragens: 2")]
    [InlineData("- Pessoas na campanha: 2")]
    [InlineData("- Itens sorteados: 6. Itens sorteados que não estão em arquivo nenhum: 2.")]
    [InlineData("- A ferramenta sugeria categorias a quem anotava: não.")]
    public void SheetSaysOnlyWhatTheFileProves(string line) => Assert.Contains(line, Sheet.Split('\n'));

    [Fact]
    public void NothingOfAnItemAPersonOrTheShiftIsInTheSheet()
    {
        var other = Content with { ShiftDays = 7, Items = [.. Content.Items.Select(item => item with { Text = "zqx outro", SaidAt = null })] };

        Assert.Equal(Sheet, Of(other));
        Assert.All(["ZQX", "ZQA", "ZQB", "TEXTO", "AUTOR", "4321", "5eed", "9100", "9200"], part => Assert.DoesNotContain(part, Sheet, StringComparison.Ordinal));
    }

    [Fact]
    public void SuggestionIsDeclared()
    {
        var suggested = Content with { Campaign = Content.Campaign with { Rules = Content.Campaign.Rules with { HasSuggestion = true } } };

        Assert.Contains("- A ferramenta sugeria categorias a quem anotava: sim.\n", Of(suggested), StringComparison.Ordinal);
    }

    [Fact]
    public void DeclaredLegalBasisIsPrinted() =>
        Assert.Contains("\nDeclarada por quem exporta, e impressa sem conferência: zqx-base (art. 0)\n", Sheet, StringComparison.Ordinal);

    [Fact]
    public void DefaultLegalBasisIsPrinted() =>
        Assert.Contains(
            ": estudos por órgão de pesquisa (LGPD art. 7º, IV, e art. 11, II, c)\n", Of(Content with { LegalBasis = DatasetSheet.DefaultLegalBasis }), StringComparison.Ordinal);

    [Theory]
    [InlineData("é pseudonimizado, não anônimo")]
    [InlineData("quem recebe não a refaz")]
    [InlineData("é o recorte de uma campanha")]
    [InlineData("números de itens muito diferentes")]
    [InlineData("Feriado, ano solto e evento nomeado")]
    [InlineData("Quem conhece o caso pode reconhecer uma pessoa")]
    [InlineData("não resiste a quem a apague")]
    [InlineData("não prova onde o selo está guardado")]
    [InlineData("sem fim comercial")]
    [InlineData("sem tentar identificar ninguém")]
    public void LimitsAreDeclared(string words) => Assert.Contains(words, Sheet, StringComparison.Ordinal);

    /// <summary>The name of a domain and the version of a taxonomy are free text, and neither can open a title or a link.</summary>
    [Fact]
    public void NameOfTheDomainStaysWithinItsLine() =>
        Assert.Contains("- Domínio: `\"zqx\\u0060\\n# Título\"`\n", Of(Content with { Domain = "zqx`\n# Título" }), StringComparison.Ordinal);

    [Fact]
    public void SyntheticSetIsTheSameInEveryExport()
    {
        var set = TextOf(Content, "sanitizacao.jsonl");

        Assert.Equal(set, TextOf(MeasuredCase.Content, "sanitizacao.jsonl"));
        Assert.Equal(
            SanitizationCases.All.Select(one => (one.Step, one.Raw, one.Sanitized, one.Occurrences.Count)),
            set.TrimEnd('\n').Split('\n').Select(line => JsonNode.Parse(line)!).Select(line =>
                ((string)line["regra"]!, (string)line["entrada"]!, (string)line["saida"]!, line["ocorrencias"]!.AsArray().Count)));
        Assert.Contains("""{"regra":"identificadores","entrada":"O documento é 123.456.789-00, pode anotar.","ocorrencias":[],"saida":"O documento é [documento], pode anotar."}""" + "\n", set, StringComparison.Ordinal);
        Assert.EndsWith(
            """{"regra":"destinos","entrada":"Passei na Prefeitura agora cedo.","ocorrencias":[{"inicio":10,"fim":20,"tipo":"LOCATION","classe":"NOUN","funcao":"obl"}],"saida":"Passei na [dado] agora cedo."}""" + "\n",
            set, StringComparison.Ordinal);
    }

    private static string Of(DatasetContent content) => TextOf(content, "ficha.md");
}
