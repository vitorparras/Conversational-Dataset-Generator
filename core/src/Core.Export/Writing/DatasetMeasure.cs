using System.Text.Json.Nodes;
using Core.Agreement;

namespace Core.Export.Writing;

/// <summary>One measure as the file tells it, with everything needed to know what it was taken over.</summary>
internal sealed record DatasetMeasure
{
    internal const string Items = "itens";

    /// <summary>What it is, the same for every measure of its kind.</summary>
    internal required string Name { get; init; }

    /// <summary>The codes it is of: a category, a dimension, a person or two of them; none when it is of the whole set.</summary>
    internal IReadOnlyList<string> Of { get; init; } = [];

    /// <summary>What credits two readings; none when it only counts.</summary>
    internal string? Function { get; init; }

    internal Fraction? Value { get; init; }

    /// <summary>What was added up; none for a coefficient, which is no quotient of two counts.</summary>
    internal Fraction? Numerator { get; init; }

    internal required int Denominator { get; init; }

    internal string DenominatorOf { get; init; } = Items;

    /// <summary>How many people read each of its items.</summary>
    internal required IReadOnlyList<ItemsOfReadings> People { get; init; }

    /// <summary>What stayed out of it, by reason.</summary>
    internal JsonObject LeftOut { get; init; } = [];

    /// <summary>What a coefficient alone would hide.</summary>
    internal JsonObject Detail { get; init; } = [];

    /// <summary>The credit that two readings alike in the convention get, in the word of the file.</summary>
    internal static string WordOf(CreditFunction function) => function == CreditFunction.Jaccard ? "jaccard" : "igualdade";

    internal static DatasetMeasure Observed(string name, ObservedAgreement observed, IReadOnlyList<ItemsOfReadings> people) => new()
    {
        Name = name,
        Function = WordOf(observed.Convention.Function),
        Value = observed.Value,
        Numerator = observed.Credit,
        Denominator = observed.Items,
        People = people,
    };

    internal JsonObject Told(string counting, string domain, string version) => new()
    {
        ["nome"] = Name,
        ["de"] = DatasetJson.List(Of.Select(code => (JsonNode?)code)),
        ["contagem"] = counting,
        ["dominio"] = domain,
        ["taxonomia"] = version,
        ["unidade"] = "item",
        ["funcao"] = Function,
        ["valor"] = Value?.Rounded(),
        ["numerador"] = Numerator?.Rounded(),
        ["denominador"] = Denominator,
        ["denominador_de"] = DenominatorOf,
        [Items] = People.Sum(items => items.Items),
        ["pessoas_por_item"] = DatasetJson.List(People.Select(items => new JsonObject { ["pessoas"] = items.Readings, [Items] = items.Items })),
        ["fora"] = LeftOut,
        ["detalhe"] = Detail,
    };
}
