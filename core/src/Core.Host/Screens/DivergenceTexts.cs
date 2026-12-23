using System.Globalization;
using Core.Agreement;
using Core.Annotation;
using Core.Persistence.Content.Arbitrating;

namespace Core.Host.Screens;

/// <summary>The words the screens of the divergences share: what two readings differ in, how long one waits, and the closed list of the motives.</summary>
internal static class DivergenceTexts
{
    /// <summary>What the form sends as the decision: one of the two readings, or neither.</summary>
    internal const string First = "1";

    internal const string Second = "2";

    internal const string Neither = "nao-decidivel";

    internal const string NeitherFits = "Nenhuma das duas serve";

    /// <summary>What the form sends as the motive of neither reading fitting, and before the code of a reason of the taxonomy.</summary>
    internal const string NeitherValue = "nenhuma";

    internal const string ReasonPrefix = "razao:";

    private const string UndecidedGroup = "Ao não decidir";

    // The motives of who chooses one reading, by what the form sends, in the order shown.
    private static readonly IReadOnlyList<(string Value, ResolutionMotive Motive, string Caption)> OfAChoice =
    [
        ("nao-cabe", ResolutionMotive.OtherDoesNotFit, "A outra não cabe na definição"),
        ("ambigua", ResolutionMotive.DefinitionAmbiguous, "A definição é ambígua"),
        ("sem-contexto", ResolutionMotive.OtherLackedContext, "Faltou contexto à outra"),
        ("outro", ResolutionMotive.Other, "Outro"),
    ];

    /// <summary>The motives as the form offers them, the ones of a choice apart from the ones of not deciding, which end with the reasons of the taxonomy of the campaign.</summary>
    internal static IReadOnlyList<Field.Option> Motives(IReadOnlyList<string> reasons, Taxonomy? inForce) =>
    [
        new("", "Escolha o motivo"),
        .. OfAChoice.Select(one => new Field.Option(one.Value, one.Caption, "Ao escolher uma leitura")),
        new(NeitherValue, NeitherFits, UndecidedGroup),
        .. reasons.Select(reason => new Field.Option(ReasonPrefix + reason, ReasonOf(reason, inForce), UndecidedGroup)),
    ];

    /// <summary>The motive the form sent, whether it is of who chooses a reading, and the reason of the taxonomy it names; none for what the form does not offer.</summary>
    internal static (ResolutionMotive Motive, bool Chooses, string? Reason)? MotiveOf(string sent)
    {
        if (OfAChoice.FirstOrDefault(one => string.Equals(one.Value, sent, StringComparison.Ordinal)) is { Value: not null } chosen)
        {
            return (chosen.Motive, true, null);
        }

        if (string.Equals(sent, NeitherValue, StringComparison.Ordinal))
        {
            return (ResolutionMotive.NeitherFits, false, null);
        }

        return sent.StartsWith(ReasonPrefix, StringComparison.Ordinal) && sent.Length > ReasonPrefix.Length
            ? (Motive: ResolutionMotive.TaxonomyReason, false, sent[ReasonPrefix.Length..])
            : null;
    }

    /// <summary>A reason for not deciding, as the list of the motives says it; none is that neither reading fits.</summary>
    internal static string ReasonOf(string? reason, Taxonomy? inForce) => reason is null ? NeitherFits : KeptMarking.CaptionOf(inForce?.UndecidedReasons ?? [], reason);

    internal static string NameOf(string id, Taxonomy? inForce) => inForce?.Categories.FirstOrDefault(one => one.Id == id)?.Label ?? id;

    internal static string AxisOf(string id, Taxonomy? inForce) => inForce?.Axes.FirstOrDefault(one => one.Id == id)?.Label ?? id;

    internal static string ValueOf(string axis, string value, Taxonomy? inForce) =>
        KeptMarking.CaptionOf(inForce?.Axes.FirstOrDefault(one => one.Id == axis)?.Values ?? [], value);

    /// <summary>What the two readings differ in, as the column of the list says it.</summary>
    internal static string DiffersIn(IReadOnlyList<string> differs, Taxonomy? inForce) => string.Join(", ", differs.Select(at => at switch
    {
        DivergenceRule.Outcome => "Uma leitura não decidiu",
        DivergenceRule.Categories => "Categorias",
        DivergenceRule.Principal => "Principal",
        _ => AxisOf(at[DivergenceRule.AxisPrefix.Length..], inForce),
    }));

    /// <summary>The same, as the line under the title of one divergence says it.</summary>
    internal static string Situation(IReadOnlyList<string> differs, Taxonomy? inForce)
    {
        if (differs.Contains(DivergenceRule.Outcome))
        {
            return "Uma leitura decidiu, a outra não";
        }

        var places = differs.Select(at => at switch
        {
            DivergenceRule.Categories => "nas categorias",
            DivergenceRule.Principal => "na principal",
            _ => $"em {AxisOf(at[DivergenceRule.AxisPrefix.Length..], inForce)}",
        }).ToList();
        return $"As leituras diferem {(places.Count == 1 ? places[0] : $"{string.Join(", ", places.SkipLast(1))} e {places[^1]}")}";
    }

    /// <summary>How many wait in the campaigns given, at least one, and since when the oldest does.</summary>
    internal static string Counted(IReadOnlyList<CampaignDivergences> campaigns, DateTimeOffset at)
    {
        var (open, age) = (campaigns.Sum(campaign => campaign.Items), AgeOf(campaigns.Min(campaign => campaign.Oldest), at));
        return open == 1 ? $"1 aberta, há {age}" : $"{CampaignFacts.Number(open)} abertas, a mais antiga há {age}";
    }

    internal static string AgeOf(DateTimeOffset opened, DateTimeOffset at) => (int)(at - opened).TotalDays switch
    {
        <= 0 => "menos de 1 dia",
        1 => "1 dia",
        var days => $"{CampaignFacts.Number(days)} dias",
    };

    internal static string ItemOf(long item) => $"Item {item.ToString(CultureInfo.InvariantCulture)}";

    internal static string CampaignOf(int campaign) => $"Campanha {campaign.ToString(CultureInfo.InvariantCulture)}";
}
