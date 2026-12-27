using System.Text;
using System.Text.Json.Nodes;
using Core.Agreement;

namespace Core.Export.Writing;

/// <summary>The files as whoever receives them reads them, so that nothing out of them enters a measure. An item goes by the place of its code among the ones the campaign file lists.</summary>
internal sealed record DatasetReadBack
{
    private readonly Dictionary<string, string> _texts;
    private readonly JsonObject _campaign;
    private readonly Dictionary<string, long> _numbers;
    private readonly HashSet<long> _repeated;
    private readonly HashSet<long> _undecidable;
    private readonly List<ItemReading> _readings;

    internal DatasetReadBack(IEnumerable<DatasetFile> files)
    {
        _texts = files.ToDictionary(file => file.Name, file => Encoding.UTF8.GetString(file.Content.Span), StringComparer.Ordinal);
        _campaign = Whole("campanha.json");
        var drawn = Objects(_campaign["itens"]);
        _numbers = drawn.Select(item => Text(item, "codigo")).Order(StringComparer.Ordinal).Select((code, place) => (code, place)).ToDictionary(one => one.code, one => (long)one.place, StringComparer.Ordinal);
        _repeated = [.. drawn.Where(item => Says(item, "conteudo_repetido")).Select(item => _numbers[Text(item, "codigo")])];
        var first = Lines("itens.jsonl").Where(item => item["repete"] is not null).ToDictionary(item => _numbers[Text(item, "codigo")], item => _numbers[Text(item, "repete")]);
        var apart = Lines("fora.jsonl");
        _undecidable = [.. apart.Select(reading => _numbers[Text(reading, "codigo")])];
        _readings = [.. Lines("anotacoes.jsonl").Concat(apart).Where(reading => Says(reading, "independente") || Says(reading, "segunda_passagem")).Select(reading => ReadingOf(reading, first))];
        BetweenPeople = [.. _readings.Where(reading => !reading.SecondPass)];
        WithSecondPasses = [.. _readings.Where(reading => !IsRepeatedAgain(reading))];
        var taxonomy = Whole("taxonomia.json");
        Version = Text(taxonomy, "version");
        Categories = [.. Objects(taxonomy["categories"]).Select(IdOf)];
        Axes = [.. Objects(taxonomy["axes"]).Select(axis => new MeasuredAxis(IdOf(axis), [.. Objects(axis["values"]).Select(IdOf)]))];
    }

    internal string Version { get; }

    internal IReadOnlyCollection<string> Categories { get; }

    internal IReadOnlyCollection<MeasuredAxis> Axes { get; }

    internal bool HasSuggestion => Says(_campaign["regras"]!, "com_sugestao");

    /// <summary>What different people said, none of them knowing what another had.</summary>
    internal IReadOnlyList<ItemReading> BetweenPeople { get; }

    /// <summary>The same with the second passes, without the ones of an item that repeats: whoever reads it again may remember the other.</summary>
    internal IReadOnlyList<ItemReading> WithSecondPasses { get; }

    /// <summary>How many second passes of each person were left out of those for being of an item that repeats.</summary>
    internal IReadOnlyDictionary<string, int> RepeatedAgain => _readings.Where(IsRepeatedAgain).CountBy(reading => reading.Person).ToDictionary(StringComparer.Ordinal);

    /// <summary>Whether something was to come back to anyone.</summary>
    internal bool HasSecondPass => Number("porcentagem_da_segunda_passagem") > 0;

    private JsonNode FirstDraw => _campaign["sorteios"]![0]!;

    /// <summary>
    /// The readings that count one item by content whichever item an undecidable one repeats, which no file says. Among the contents in the order of their first codes, every one from the
    /// first undecidable on may be another one before it.
    /// </summary>
    internal IReadOnlyList<ItemReading> WithoutTheUncertain()
    {
        var contents = BetweenPeople.Where(reading => reading.Item is { } item && _repeated.Contains(item)).GroupBy(reading => reading.Item!.Value).Where(item => item.Count() > 1)
            .GroupBy(item => ContentOf(item.First())).OrderBy(content => content.Min(item => item.Key)).Select(content => content.Key).ToList();
        var undecidable = contents.FindIndex(content => content is { } item && _undecidable.Contains(item));
        var uncertain = undecidable < 0 ? [] : contents.Skip(Math.Max(undecidable, 1)).ToHashSet();
        return [.. BetweenPeople.Where(reading => reading.Item is null || !uncertain.Contains(ContentOf(reading)))];
    }

    /// <summary>Why the first draw is not redone from the files; none when it is.</summary>
    internal string? WhyTheDrawIsNotRedone => (string?)FirstDraw["motivo"];

    /// <summary>The items drawn to come back to each person, by their code, and how many of them did not.</summary>
    internal IReadOnlyList<(string Person, int Drawn, int NotRead)> Returning()
    {
        var people = Objects(_campaign["pessoas"]).Select((person, place) => (Code: Text(person, "codigo"), Place: (long)place)).ToDictionary(person => person.Place, person => person.Code);
        var readers = Objects(_campaign["itens"]).ToDictionary(
            item => _numbers[Text(item, "codigo")],
            IReadOnlySet<long> (item) => people.Where(person => item["ja_lido_por"]!.AsArray().Any(reader => (string?)reader == person.Value)).Select(person => person.Key).ToHashSet());
        var seed = new DrawSeed(Text(FirstDraw, "semente"), _numbers.ToDictionary(name => name.Value, name => name.Key));
        var again = _readings.Where(reading => reading.SecondPass).Select(reading => (reading.Person, reading.Item)).ToHashSet();
        return
        [
            .. from share in CampaignDraw.Of(seed, people, readers, Number("porcentagem_em_par"))
               let person = people[share.Key]
               let drawn = share.Value.Select(item => new DrawnItem(item, readers[item].Contains(share.Key), _repeated.Contains(item))).ToList()
               let returning = CampaignDraw.Returning(seed, person, drawn, Number("porcentagem_da_segunda_passagem"))
               where returning.Count > 0
               select (person, returning.Count, returning.Count(item => !again.Contains((person, item))))
        ];
    }

    private static long? ContentOf(ItemReading reading) => reading.FirstOccurrence ?? reading.Item;

    private static List<JsonObject> Objects(JsonNode? list) => [.. list!.AsArray().Select(one => one!.AsObject())];

    private static string Text(JsonNode node, string name) => (string)node[name]!;

    private static bool Says(JsonNode node, string name) => (bool)node[name]!;

    private static string IdOf(JsonObject node) => Text(node, "id");

    private bool IsRepeatedAgain(ItemReading reading) => reading is { SecondPass: true, Item: { } item } && _repeated.Contains(item);

    private int Number(string rule) => (int)_campaign["regras"]![rule]!;

    private JsonObject Whole(string file) => JsonNode.Parse(_texts[file])!.AsObject();

    private List<JsonObject> Lines(string file) => [.. _texts[file].Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonNode.Parse(line)!.AsObject())];

    private ItemReading ReadingOf(JsonObject reading, Dictionary<long, long> first)
    {
        long? item = Text(reading, "alvo") == "item" ? _numbers[Text(reading, "codigo")] : null;
        List<string> categories = [.. reading["categorias"]!.AsArray().Select(category => (string)category!)];
        return new ItemReading(item, Text(reading, "pessoa"), categories, (string?)reading["principal"], Says(reading, "principal_por_empate"), item is { } code && first.TryGetValue(code, out var other) ? other : null)
        {
            Dimensions = Objects(reading["dimensoes"]).ToDictionary(value => Text(value, "eixo"), value => Text(value, "valor"), StringComparer.Ordinal),
            SecondPass = Says(reading, "segunda_passagem"),
        };
    }
}
