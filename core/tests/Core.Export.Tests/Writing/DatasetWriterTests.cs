using System.Globalization;
using System.Text.RegularExpressions;
using Core.Export.Writing;
using static Core.Export.Tests.Writing.DatasetCase;

namespace Core.Export.Tests.Writing;

/// <summary>What the files of the set say, and what none of them does.</summary>
public sealed class DatasetWriterTests
{
    [Fact]
    public void ShiftIsNotWrittenByWhoLogsTheContent() =>
        Assert.DoesNotContain("4321", (Content with { ShiftDays = -4321 }).ToString(), StringComparison.Ordinal);

    [Fact]
    public void ItemLeavesWithEverythingTheFormatNamesAndNothingElse() =>
        Assert.Equal(
            """{"codigo":"ZQX8","conversa":"ZQX9","posicao":2,"responde_a":1,"instante":"2019-05-05T08:01:30Z","autor":"AUTOR_1","forma":"conversation","texto":"TEXTO_ZQX8: é\n\u0022fim\u0022","repete":null}""",
            TextOf(Content, "itens.jsonl").Split('\n')[2]);

    [Fact]
    public void ReadingLeavesWithEverythingTheFormatNamesAndNothingElse() =>
        Assert.Equal(
            """{"alvo":"item","codigo":"ZQX2","pessoa":"ZQA-222","segunda_passagem":false,"independente":true,"com_sugestao":false,"categorias":["zqx-cat-a","zqx-cat-b"],"principal":"zqx-cat-b","principal_por_empate":false,"dimensoes":[{"eixo":"zqx-eixo","valor":"alto"}],"motivo_de_nao_decidir":null,"apoio":[],"apoio_no_todo":false,"escopo":{"primeiro":"ZQX2","ultimo":null,"vizinho_lido":true,"itens_lidos":3}}""",
            TextOf(Content, "anotacoes.jsonl").Split('\n')[0]);

    [Theory]
    [InlineData("segunda_passagem")]
    [InlineData("independente")]
    [InlineData("com_sugestao")]
    [InlineData("principal_por_empate")]
    [InlineData("apoio_no_todo")]
    public void WhatHoldsForTheReadingIsTheOnlyThingSaidToHold(string name)
    {
        var reading = Reading with
        {
            IsSecondPass = name == "segunda_passagem",
            IsIndependent = name == "independente",
            HadSuggestion = name == "com_sugestao",
            IsPrincipalDerived = name == "principal_por_empate",
            IsSupportedByTheWhole = name == "apoio_no_todo",
        };

        Assert.Equal([name], NamesOfTheTrue(Assert.Single(LinesOf(Content with { Readings = [reading] }, "anotacoes.jsonl"))));
    }

    [Fact]
    public void ConversationWhosePlacesAreEqualIsNamedByTheFirstCodeWhateverTheOrderOfEntry()
    {
        DatasetItem[] items = [.. Content.Items.Select(item => item with { Position = 1 })];
        DatasetItem[][] entries = [items, [.. items.Reverse()]];

        Assert.All(entries, entry => Assert.Equal(["ZQX2", "ZQX8", "ZQX8"], Texts(LinesOf(Content with { Items = entry }, "itens.jsonl").Select(line => line["conversa"]))));
    }

    [Fact]
    public void OrderOfTheFileIsNotTheOrderOfEntry()
    {
        Assert.Equal(["ZQX2", "ZQX9", "ZQX8"], Texts(LinesOf(Content, "itens.jsonl").Select(line => line["codigo"])));
        Assert.Equal(["ZQX2", "ZQX9", "ZQX9", "ZQX9"], Texts(LinesOf(Content, "anotacoes.jsonl").Select(line => line["codigo"])));
        Assert.Equal(["ZQX2", "ZQX7", "ZQX8", "ZQX9"], Texts(ObjectOf(Content, "campanha.json")["itens"]!.AsArray().Select(item => item!["codigo"])));
    }

    [Fact]
    public void IntervalsAreKept()
    {
        var moments = LinesOf(Content, "itens.jsonl").ToDictionary(line => (string)line["codigo"]!, line => DateTimeOffset.Parse((string)line["instante"]!, CultureInfo.InvariantCulture));

        Assert.All(Content.Items, item => Assert.Equal(item.SaidAt!.Value.AddDays(Days), moments[item.Code]));
        Assert.Equal(TimeSpan.FromSeconds(90), moments["ZQX8"] - moments["ZQX9"]);
    }

    [Fact]
    public void OnlyMessagesCarryAMoment()
    {
        var dated = DatasetWriter.Of(Content).Where(file => Matches(TextOf(file), @"\d{4}-\d{2}-\d{2}|\d{2}:\d{2}")).Select(file => file.Name);

        Assert.Equal(["itens.jsonl"], dated);
        Assert.All(LinesOf(Content, "itens.jsonl"), line => Assert.Single(line, field => Matches(field.Value?.ToJsonString() ?? "", @"\d{4}-\d{2}-\d{2}")));
    }

    [Fact]
    public void TwoReadingsAndTheirResolutionAreApart()
    {
        var readings = LinesOf(Content, "anotacoes.jsonl").Where(line => (string?)line["codigo"] == "ZQX9" && (string?)line["alvo"] == "item").ToArray();

        Assert.Equal([PersonA, PersonB], Texts(readings.Select(line => line["pessoa"])));
        Assert.Equal(["zqx-cat-b", "zqx-cat-a"], Texts(readings.Select(line => line["principal"])));
        Assert.Equal(
            """
            {"tipo":"arbitragem","codigo":"ZQX7","leitura_escolhida":null,"nao_decidivel":true,"motivo":"taxonomy_reason","motivo_de_nao_decidir":"zqx-motivo"}
            {"tipo":"arbitragem","codigo":"ZQX9","leitura_escolhida":"ZQB-333","nao_decidivel":false,"motivo":"other_does_not_fit","motivo_de_nao_decidir":null}

            """.ReplaceLineEndings("\n"),
            TextOf(Content, "arbitragens.jsonl"));
    }

    [Fact]
    public void PrincipalIsToldTheOthersHaveNoOrderAndTheDimensionsAreApart()
    {
        var reading = LinesOf(Content, "anotacoes.jsonl").First(line => (string?)line["codigo"] == "ZQX9");

        Assert.Equal("""["zqx-cat-a","zqx-cat-b"]""", reading["categorias"]!.ToJsonString());
        Assert.Equal("zqx-cat-b", (string?)reading["principal"]);
        Assert.Equal("""[{"eixo":"zqx-eixo","valor":"alto"}]""", reading["dimensoes"]!.ToJsonString());
    }

    [Fact]
    public void NoPersonIsNamed()
    {
        var people = LinesOf(Content, "anotacoes.jsonl").Concat(LinesOf(Content, "fora.jsonl")).Select(line => (string)line["pessoa"]!).ToArray();

        Assert.Equal(6, people.Length);
        Assert.Subset(ObjectOf(Content, "campanha.json")["pessoas"]!.AsArray().Select(person => (string)person!["codigo"]!).ToHashSet(), people.ToHashSet());
    }

    [Fact]
    public void NothingTellsTheOrigin()
    {
        string[] numbers = [.. new[] { FirstConversation, SecondConversation, SharedContent, Days, -Days }.Select(number => number.ToString(CultureInfo.InvariantCulture))];

        Assert.All(DatasetWriter.Of(Content).Append(ManifestOf(Content)), file => Assert.All(numbers, number => Assert.DoesNotContain(number, TextOf(file), StringComparison.Ordinal)));
    }

    [Fact]
    public void CodeOfAnItemInNoFileIsSaidNowhereNotEvenByAReadingOfWhatIsAroundIt()
    {
        Assert.All(DatasetWriter.Of(Content).Append(ManifestOf(Content)), file =>
        {
            Assert.DoesNotContain(Emptied, TextOf(file), StringComparison.Ordinal);
            Assert.DoesNotContain(Stricter, TextOf(file), StringComparison.Ordinal);
        });
        Assert.Equal("""[{"codigo":"ZQX9","inicio":0,"fim":4}]""", LinesOf(Content, "anotacoes.jsonl").Single(line => (string?)line["alvo"] == "conversa")["apoio"]!.ToJsonString());
        Assert.Equal("""{"primeiro":"ZQX2","ultimo":null,"vizinho_lido":true,"itens_lidos":3}""", LinesOf(Content, "anotacoes.jsonl")[0]["escopo"]!.ToJsonString());
    }

    [Fact]
    public void ReadingOfAConversationOfWhichNothingLeavesIsRefusedAndNeverDropped()
    {
        var content = Content with { Readings = [.. Content.Readings, new() { Conversation = 910013, Person = PersonA, Categories = ["zqx-cat-a"], Principal = "zqx-cat-a", IsPrincipalDerived = false }] };

        var refused = Assert.Throws<ArgumentException>(() => DatasetWriter.Of(content));

        Assert.DoesNotContain("910013", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UndecidableHasItsReadingsApartAndNoText()
    {
        Assert.Equal([PersonA, PersonB], Texts(LinesOf(Content, "fora.jsonl").Select(line => line["pessoa"])));
        Assert.All(LinesOf(Content, "fora.jsonl"), line => Assert.Equal(Undecidable, (string?)line["codigo"]));
        Assert.DoesNotContain(Undecidable, TextOf(Content, "itens.jsonl") + TextOf(Content, "anotacoes.jsonl"), StringComparison.Ordinal);
    }

    [Fact]
    public void RepeatedContentPointsToTheFirstCodeThatLeaves() =>
        Assert.Equal([null, "ZQX2", null], Texts(LinesOf(Content, "itens.jsonl").Select(line => line["repete"])));

    [Fact]
    public void ItemThatMayNotLeaveOrIsMissingIsNeverWritten()
    {
        var more = Content with { Items = [.. Content.Items, Content.Items[0] with { Code = Undecidable }] };
        var fewer = Content with { Items = [.. Content.Items.Skip(1)] };

        _ = Assert.Throws<ArgumentException>(() => DatasetWriter.Of(more));
        _ = Assert.Throws<ArgumentException>(() => DatasetWriter.Of(fewer));
    }

    private static bool Matches(string text, string pattern) => Regex.IsMatch(text, pattern, RegexOptions.None, TimeSpan.FromSeconds(1));
}
