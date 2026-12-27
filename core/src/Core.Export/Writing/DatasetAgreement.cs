using System.Text.Json.Nodes;
using Core.Agreement;

namespace Core.Export.Writing;

/// <summary>Every measure the readings of the file sustain, by the arithmetic the screens use and with nothing hidden.</summary>
internal static class DatasetAgreement
{
    private const string OtherOrigin = "principal_escolhido_contra_empate";

    /// <summary>The measures between people, with the occurrences of a content counted one way.</summary>
    internal static IEnumerable<DatasetMeasure> BetweenPeople(IReadOnlyList<ItemReading> readings, CampaignConventions conventions)
    {
        var measured = CampaignMeasure.Of(readings, conventions);
        var items = MeasuredItems.Select(readings, conventions.ReplicatedCounting).Items;
        return
        [
            Entered(measured),
            .. OfTheSet(measured.All, items),
            .. measured.All.Dimensions.Axes.Select(axis =>
                DatasetMeasure.Observed("concordancia_por_dimensao", axis.Observed, PeopleOf(items, item => item.All(reading => reading.Dimensions.ContainsKey(axis.Axis.Axis))))
                    with { Of = [axis.Axis.Axis], LeftOut = new JsonObject { ["sem_valor"] = axis.WithoutValue } }),
            .. measured.All.Kappa.Select(pair => Kappa(pair, items)),
            .. OfWhereItSits(measured.Diagnosis!, measured.All.Observed.Principal.Observed.Items, items)
        ];
    }

    /// <summary>How much each person agrees with their own earlier reading.</summary>
    internal static IEnumerable<DatasetMeasure> WithThemselves(DatasetReadBack read)
    {
        var again = read.RepeatedAgain;
        var people = read.WithSecondPasses.Where(reading => reading.SecondPass).Select(reading => reading.Person).Concat(again.Keys).Distinct().ToDictionary(person => person, _ => 0);
        var conventions = new CampaignConventions(ReplicatedCounting.Every, read.Axes, read.HasSuggestion) { Returning = people };
        return CampaignMeasure.Of(read.WithSecondPasses, conventions).Consistency.SelectMany(own => new[]
        {
            OfOnePerson("consigo_total", own.All.Total),
            OfOnePerson("consigo_parcial", own.All.Partial),
            OfOnePerson("consigo_principal", own.All.Principal.Observed),
        }.Select(measure => measure with
        {
            Of = [own.Person],
            LeftOut = new JsonObject
            {
                ["conteudo_repetido"] = again.GetValueOrDefault(own.Person),
                ["sem_a_primeira_leitura"] = own.All.Base.SingleReading,
                ["sem_decisao"] = own.All.Base.Undecided,
                [OtherOrigin] = measure.Name == "consigo_principal" ? own.All.Principal.ChosenAgainstTied : 0,
            },
        }));
    }

    /// <summary>How many of the items drawn to come back to each person did not.</summary>
    internal static IEnumerable<DatasetMeasure> NotReadAgain(DatasetReadBack read) => read.Returning().Select(share => new DatasetMeasure
    {
        Name = "segunda_leitura_que_faltou",
        Of = [share.Person],
        Value = Fraction.Of(share.NotRead, share.Drawn),
        Numerator = Fraction.Of(share.NotRead, 1),
        Denominator = share.Drawn,
        People = [new(1, share.Drawn)],
    });

    private static DatasetMeasure Entered(CampaignMeasurement measured)
    {
        var entered = measured.All.Observed.Base;
        var read = measured.People.Sum(items => items.Items);
        return new DatasetMeasure
        {
            Name = "itens_medidos",
            Value = read == 0 ? null : Fraction.Of(entered.Items, read),
            Numerator = Fraction.Of(entered.Items, 1),
            Denominator = read,
            People = measured.People,
            LeftOut = new JsonObject
            {
                ["uma_leitura_so"] = entered.SingleReading,
                ["sem_decisao"] = entered.Undecided,
                ["outra_ocorrencia_conta"] = entered.Replicated,
                ["leituras_da_conversa_inteira"] = entered.WholeMaterial,
            },
        };
    }

    private static IEnumerable<DatasetMeasure> OfTheSet(MeasuredAgreement measured, IReadOnlyList<IReadOnlyList<ItemReading>> items)
    {
        var principal = measured.Observed.Principal;
        return
        [
            DatasetMeasure.Observed("concordancia_total", measured.Observed.Total, PeopleOf(items, _ => true)),
            DatasetMeasure.Observed("concordancia_parcial", measured.Observed.Partial, PeopleOf(items, _ => true)),
            DatasetMeasure.Observed("concordancia_principal", principal.Observed, PeopleOf(items, HasSameOrigin)) with
            {
                LeftOut = new JsonObject { [OtherOrigin] = principal.ChosenAgainstTied },
                Detail = new JsonObject { ["itens_com_empate"] = principal.Tied },
            },
            Alpha("alfa_uniforme", measured.Alpha, measured.Alpha.Uniform),
            Alpha("alfa_de_sobreposicao", measured.Alpha, measured.Alpha.Overlap)
        ];
    }

    private static DatasetMeasure Alpha(string name, CampaignAlpha alpha, AlphaCoefficient coefficient) => new()
    {
        Name = name,
        Function = DatasetMeasure.WordOf(coefficient.Convention.Function),
        Value = coefficient.Value,
        Denominator = alpha.Readings,
        DenominatorOf = "leituras",
        People = alpha.Items,
        Detail = new JsonObject { ["discordancia_observada"] = coefficient.ObservedDisagreement?.Rounded(), ["discordancia_ao_acaso"] = coefficient.ChanceDisagreement?.Rounded() },
    };

    private static DatasetMeasure Kappa(PairKappa pair, IReadOnlyList<IReadOnlyList<ItemReading>> items)
    {
        string[] two = [pair.First.Person, pair.Second.Person];
        var people = PeopleOf(items, item => HasSameOrigin([.. item.Where(reading => two.Contains(reading.Person))]));
        return DatasetMeasure.Observed("kappa_por_par", pair.Observed, people) with
        {
            Of = two,
            Value = pair.Value,
            Numerator = null,
            LeftOut = new JsonObject { [OtherOrigin] = pair.ChosenAgainstTied },
            Detail = new JsonObject
            {
                ["concordancia_observada"] = pair.Observed.Value?.Rounded(),
                ["concordancia_ao_acaso"] = pair.Chance?.Rounded(),
                ["peso_da_categoria_mais_usada"] = pair.Concentration?.Rounded(),
            },
        };
    }

    private static IEnumerable<DatasetMeasure> OfWhereItSits(Diagnosis diagnosis, int compared, IReadOnlyList<IReadOnlyList<ItemReading>> items) =>
    [
        .. diagnosis.Categories.Select(category =>
            Followed("concordancia_por_categoria", category, PeopleOf(items, item => item.Any(reading => reading.Categories.Contains(category.Category)))) with { Of = [category.Category] }),
        .. diagnosis.People.SelectMany(person => person.Categories.Select(category =>
            Followed(
                "concordancia_por_pessoa_e_categoria",
                category,
                PeopleOf(items, item => item.Any(reading => reading.Person == person.Person && reading.Categories.Contains(category.Category)))) with { Of = [person.Person, category.Category] })),
        .. diagnosis.Swaps.Select(swap => new DatasetMeasure
        {
            Name = "troca_de_principal",
            Of = [swap.First, swap.Second],
            Value = Fraction.Of(swap.Items, compared),
            Numerator = Fraction.Of(swap.Items, 1),
            Denominator = compared,
            People = PeopleOf(items, HasSameOrigin),
        })
    ];

    private static DatasetMeasure Followed(string name, CategoryCompany category, IReadOnlyList<ItemsOfReadings> people) => new()
    {
        Name = name,
        Function = DatasetMeasure.WordOf(CreditFunction.Equality),
        Value = category.Value,
        Numerator = category.Followed,
        Denominator = category.Uses,
        DenominatorOf = "leituras com a categoria",
        People = people,
    };

    private static DatasetMeasure OfOnePerson(string name, ObservedAgreement observed) => DatasetMeasure.Observed(name, observed, observed.Items == 0 ? [] : [new(1, observed.Items)]);

    private static List<ItemsOfReadings> PeopleOf(IReadOnlyList<IReadOnlyList<ItemReading>> items, Func<IReadOnlyList<ItemReading>, bool> enters) =>
        [.. items.Where(enters).CountBy(item => item.Count).OrderBy(read => read.Key).Select(read => new ItemsOfReadings(read.Key, read.Value))];

    // Two principals are compared when both were chosen or both came from a tie.
    private static bool HasSameOrigin(IReadOnlyList<ItemReading> readings) => readings.CountBy(reading => reading.PrincipalDerived).Any(origin => origin.Value > 1);
}
