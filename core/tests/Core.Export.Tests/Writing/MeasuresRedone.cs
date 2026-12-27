using System.Text.Json.Nodes;
using Core.Export.Writing;

namespace Core.Export.Tests.Writing;

/// <summary>The measures by what docs/operacao/065-formato-cdg-dataset-1.md says of each, from the text of the files alone: nothing here calls the arithmetic the writer uses.</summary>
internal sealed class MeasuresRedone
{
    private readonly List<Said> _said;
    private readonly HashSet<string> _repeated;
    private readonly JsonObject _taxonomy;
    private readonly Dictionary<string, string> _contents;

    /// <param name="content">The records the files are written from.</param>
    /// <param name="repeats">Which item each one repeats, when the files do not say; none leaves only what they do.</param>
    internal MeasuresRedone(DatasetContent content, IReadOnlyDictionary<string, string>? repeats = null)
    {
        _taxonomy = DatasetCase.ObjectOf(content, "taxonomia.json");
        _repeated = [.. DatasetCase.ObjectOf(content, "campanha.json")["itens"]!.AsArray().Where(item => (bool)item!["conteudo_repetido"]!).Select(item => (string)item!["codigo"]!)];
        _contents = DatasetCase.LinesOf(content, "itens.jsonl").Where(item => item["repete"] is not null).ToDictionary(item => (string)item["codigo"]!, item => (string)item["repete"]!);
        foreach (var (item, other) in repeats ?? new Dictionary<string, string>())
        {
            _contents[item] = other;
        }

        _said = [.. DatasetCase.LinesOf(content, "anotacoes.jsonl").Concat(DatasetCase.LinesOf(content, "fora.jsonl")).Where(line => (string?)line["alvo"] == "item").Select(line => new Said(line))];
    }

    /// <summary>Every measure between people, by its name and what it is of.</summary>
    internal SortedDictionary<string, decimal?> BetweenPeople(bool everyOccurrence)
    {
        var read = _said.Where(one => one.Independent && !one.Again).GroupBy(one => one.Item).Select(item => item.ToList()).ToList();
        var compared = read.Where(item => item.Count > 1);
        var counted = everyOccurrence ? compared : compared.GroupBy(item => _contents.GetValueOrDefault(item[0].Item, item[0].Item)).Select(same => same.MinBy(item => item[0].Item, StringComparer.Ordinal)!);
        var items = counted.Where(item => item.TrueForAll(one => one.Categories.Count > 0)).ToList();
        var told = new SortedDictionary<string, decimal?>(StringComparer.Ordinal) { ["itens_medidos"] = Over(items.Count, read.Count) };
        AddSets(told, items);
        AddPrincipals(told, items);
        AddCategories(told, items);
        foreach (var axis in Ids("axes"))
        {
            var valued = items.Where(item => item.TrueForAll(one => one.Values.ContainsKey(axis))).ToList();
            told[$"concordancia_por_dimensao {axis}"] = Over(valued.Sum(item => PairsOf(item).Average(pair => pair.One.Values[axis] == pair.Other.Values[axis] ? 1m : 0m)), valued.Count);
        }

        return told;
    }

    /// <summary>Every measure of a person against themselves, by its name and the person.</summary>
    internal SortedDictionary<string, decimal?> WithThemselves()
    {
        var told = new SortedDictionary<string, decimal?>(StringComparer.Ordinal);
        foreach (var person in _said.Where(one => one.Again).GroupBy(one => one.Person))
        {
            var twice = person.Where(one => !_repeated.Contains(one.Item))
                .SelectMany(again => _said.Where(one => one.Item == again.Item && one.Person == again.Person && one.Independent && !one.Again), (Other, One) => (One, Other))
                .Where(pair => pair.One.Categories.Count > 0 && pair.Other.Categories.Count > 0).ToList();
            var alike = twice.Where(pair => pair.One.Tied == pair.Other.Tied).ToList();
            told[$"consigo_total {person.Key}"] = Over(twice.Sum(pair => Same(pair)), twice.Count);
            told[$"consigo_parcial {person.Key}"] = Over(twice.Sum(pair => Overlap(pair)), twice.Count);
            told[$"consigo_principal {person.Key}"] = Over(alike.Count(pair => pair.One.Principal == pair.Other.Principal), alike.Count);
        }

        return told;
    }

    private static void AddSets(SortedDictionary<string, decimal?> told, List<List<Said>> items)
    {
        told["concordancia_total"] = Over(items.Sum(item => PairsOf(item).Average(Same)), items.Count);
        told["concordancia_parcial"] = Over(items.Sum(item => PairsOf(item).Average(Overlap)), items.Count);
        told["alfa_uniforme"] = Alpha(items, Same);
        told["alfa_de_sobreposicao"] = Alpha(items, Overlap);
    }

    private static void AddPrincipals(SortedDictionary<string, decimal?> told, List<List<Said>> items)
    {
        var alike = items.Select(item => PairsOf(item).Where(pair => pair.One.Tied == pair.Other.Tied).ToList()).Where(pairs => pairs.Count > 0).ToList();
        told["concordancia_principal"] = Over(alike.Sum(pairs => pairs.Average(pair => pair.One.Principal == pair.Other.Principal ? 1m : 0m)), alike.Count);
        foreach (var swap in alike.SelectMany(pairs => pairs.Where(pair => pair.One.Principal != pair.Other.Principal).Select(pair => TwoOf(pair.One.Principal!, pair.Other.Principal!)).Distinct()).GroupBy(two => two))
        {
            told[$"troca_de_principal {swap.Key}"] = Over(swap.Count(), alike.Count);
        }

        foreach (var two in alike.SelectMany(pairs => pairs).GroupBy(pair => TwoOf(pair.One.Person, pair.Other.Person)))
        {
            decimal shared = two.Count();
            var observed = two.Count(pair => pair.One.Principal == pair.Other.Principal) / shared;
            var ofOne = two.SelectMany(pair => new[] { pair.One, pair.Other }).ToLookup(one => one.Person);
            var chance = ofOne.First().GroupBy(one => one.Principal).Sum(use => use.Count() * ofOne.Last().Count(one => one.Principal == use.Key)) / (shared * shared);
            told[$"kappa_por_par {two.Key}"] = chance == 1 ? null : Round((observed - chance) / (1 - chance));
        }
    }

    private void AddCategories(SortedDictionary<string, decimal?> told, List<List<Said>> items)
    {
        var uses = items.SelectMany(item => item.SelectMany(one => one.Categories.Select(category =>
            (one.Person, Category: category, Followed: item.Count(other => other != one && other.Categories.Contains(category)) / (decimal)(item.Count - 1))))).ToList();
        foreach (var category in Ids("categories"))
        {
            told[$"concordancia_por_categoria {category}"] = Over(uses.Where(use => use.Category == category).Sum(use => use.Followed), uses.Count(use => use.Category == category));
        }

        foreach (var own in uses.GroupBy(use => $"{use.Person} {use.Category}"))
        {
            told[$"concordancia_por_pessoa_e_categoria {own.Key}"] = Over(own.Sum(use => use.Followed), own.Count());
        }
    }

    private IEnumerable<string> Ids(string list) => _taxonomy[list]!.AsArray().Select(one => (string)one!["id"]!);

    // One less the disagreement within the items over the one between any two readings.
    private static decimal? Alpha(List<List<Said>> items, Func<(Said One, Said Other), decimal> alike)
    {
        var all = items.SelectMany(item => item).ToList();
        if (all.Count == 0)
        {
            return null;
        }

        var within = items.Sum(item => PairsOf(item).Average(pair => 1 - alike(pair)) * item.Count) / all.Count;
        var chance = PairsOf(all).Average(pair => 1 - alike(pair));
        return chance == 0 ? null : Round(1 - (within / chance));
    }

    private static List<(Said One, Said Other)> PairsOf(List<Said> said) => [.. said.SelectMany((one, place) => said.Skip(place + 1).Select(other => (one, other)))];

    private static decimal Same((Said One, Said Other) pair) => pair.One.Categories.SetEquals(pair.Other.Categories) ? 1 : 0;

    private static decimal Overlap((Said One, Said Other) pair) =>
        pair.One.Categories.Intersect(pair.Other.Categories).Count() / (decimal)pair.One.Categories.Union(pair.Other.Categories).Count();

    private static string TwoOf(string one, string other) => string.Join(' ', new[] { one, other }.Order(StringComparer.Ordinal));

    private static decimal? Over(decimal credit, int of) => of == 0 ? null : Round(credit / of);

    private static decimal Round(decimal value) => Math.Round(value, 6, MidpointRounding.AwayFromZero);

    private sealed class Said
    {
        public Said(JsonObject line)
        {
            Item = (string)line["codigo"]!;
            Person = (string)line["pessoa"]!;
            Again = (bool)line["segunda_passagem"]!;
            Independent = (bool)line["independente"]!;
            Categories = [.. line["categorias"]!.AsArray().Select(category => (string)category!)];
            Principal = (string?)line["principal"];
            Tied = (bool)line["principal_por_empate"]!;
            Values = line["dimensoes"]!.AsArray().ToDictionary(value => (string)value!["eixo"]!, value => (string)value!["valor"]!);
        }

        public string Item { get; }
        public string Person { get; }
        public bool Again { get; }
        public bool Independent { get; }
        public HashSet<string> Categories { get; }
        public string? Principal { get; }
        public bool Tied { get; }
        public Dictionary<string, string> Values { get; }
    }
}
