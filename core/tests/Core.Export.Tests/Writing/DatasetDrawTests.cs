using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Core.Export.Writing;
using static Core.Export.Tests.Writing.DatasetCase;
using static Core.Export.Tests.Writing.MeasuredCase;

namespace Core.Export.Tests.Writing;

/// <summary>The first draw redone by what docs/arquitetura/008-modulo-anotacao.md says, from the text of the files alone, against the measure that comes from it.</summary>
public sealed class DatasetDrawTests
{
    private static readonly string[] Codes = [.. Enumerable.Range(10, 40).Reverse().Select(number => $"ZQM{number}")];

    [Fact]
    public void DrawIsRedoneFromTheFileAlone()
    {
        var content = Drawn();
        var campaign = ObjectOf(content, "campanha.json");
        var rules = campaign["regras"]!;
        var seed = (string)campaign["sorteios"]![0]!["semente"]!;
        var items = campaign["itens"]!.AsArray().ToDictionary(item => (string)item!["codigo"]!, item => item!.AsObject());
        var again = LinesOf(content, "anotacoes.jsonl").Where(line => (bool)line["segunda_passagem"]!).Select(line => $"{line["pessoa"]} {line["codigo"]}").ToHashSet();

        var expected = Divided(seed, [.. Texts(campaign["pessoas"]!.AsArray().Select(person => person!["codigo"])).Select(code => code!)], items, (int)rules["porcentagem_em_par"]!).ToDictionary(share => share.Key, share =>
        {
            var free = share.Value.Where(item => !Texts(items[item]["ja_lido_por"]!.AsArray()).Contains(share.Key) && !(bool)items[item]["conteudo_repetido"]!);
            var back = InOrder(seed, $"return/{share.Key}", free).Take((int)Math.Ceiling((int)rules["porcentagem_da_segunda_passagem"]! * share.Value.Count / 100m)).ToList();
            return (NotRead: back.Count(item => !again.Contains($"{share.Key} {item}")), Drawn: back.Count);
        });

        Assert.True((bool)campaign["sorteios"]![0]!["refaz_so_com_o_arquivo"]!);
        Assert.Equal(expected, ObjectOf(content, "medidas.json")["medidas"]!.AsArray().Where(measure => (string?)measure!["nome"] == "segunda_leitura_que_faltou")
            .ToDictionary(measure => (string)measure!["de"]![0]!, measure => ((int)measure!["numerador"]!, (int)measure["denominador"]!)));
        Assert.Equal(0, expected[A].NotRead);
        Assert.InRange(expected[B].NotRead, 1, expected[B].Drawn - 1);
        Assert.Equal(expected[C].Drawn, expected[C].NotRead);
    }

    /// <summary>One of the people read everything again, another every other item, and the last one nothing.</summary>
    private static DatasetContent Drawn()
    {
        DatasetReading[] readings =
        [
            .. Codes.Select(code => Reading(code, A, "zqx-a")), .. Codes.Select(code => Again(code, A, "zqx-a")),
            .. Codes.Where((_, place) => place % 2 == 0).Select(code => Again(code, B, "zqx-a")),
        ];
        var content = MeasuredCase.Of(readings, new() { [Codes[3]] = 1, [Codes[8]] = 1, [Codes[21]] = 1 }, []);
        return content with
        {
            Resolutions = [],
            Campaign = content.Campaign with { Drawn = [.. content.Campaign.Drawn.Select((item, place) => item with { ReadBefore = (string[])[.. new[] { B, C, A }.Take(EarlierAt(place))] })] },
        };
    }

    private static int EarlierAt(int place) => (place % 9, place % 5) switch
    {
        (0, _) => 2,
        (_, 0) => 1,
        _ => 0
    };

    private static Dictionary<string, List<string>> Divided(string seed, string[] people, Dictionary<string, JsonObject> items, int percent)
    {
        var lists = people.ToDictionary(code => code, _ => new List<string>());
        var together = new Dictionary<string, int>();
        var inOrder = InOrder(seed, "pair", items.Keys);
        var pairs = inOrder.Where(item => Unread(item).Length >= 2).Take((int)Math.Ceiling(percent * items.Count / 100m)).ToList();
        foreach (var item in pairs)
        {
            var able = Unread(item);
            var (one, other) = able.SelectMany(first => able.Where(code => string.CompareOrdinal(code, first) > 0), (first, second) => (first, second))
                .MinBy(pair => (lists[pair.first].Count + lists[pair.second].Count, together.GetValueOrDefault(pair.first + pair.second)));
            together[one + other] = together.GetValueOrDefault(one + other) + 1;
            lists[one].Add(item);
            lists[other].Add(item);
        }

        foreach (var item in inOrder.Except(pairs).OrderByDescending(item => people.Length - Unread(item).Length))
        {
            lists[Unread(item).DefaultIfEmpty(people[0]).MinBy(code => lists[code].Count)!].Add(item);
        }

        return lists;

        string[] Unread(string item) => [.. people.Except(Texts(items[item]["ja_lido_por"]!.AsArray()).Select(code => code!)).Order(StringComparer.Ordinal)];
    }

    private static List<string> InOrder(string seed, string use, IEnumerable<string> items) =>
        [.. items.OrderBy(item => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}/{use}/{item}"))), StringComparer.Ordinal)];
}
