using System.Globalization;
using Core.Agreement;
using Core.Persistence.Content.Measuring;

namespace Core.Host.Screens;

/// <summary>The words the screens of the agreement share: a value, a result that is not shown, and why two campaigns are not put side by side.</summary>
internal static class MeasurementTexts
{
    /// <summary>What a result that would give back a hidden one shows in its place.</summary>
    internal const string HiddenAlong = "Escondido para não revelar poucos itens";

    internal const string SmallBase = "Base pequena";

    /// <summary>What a result shows with nothing to compare, or when chance alone gives full agreement.</summary>
    internal const string NoValue = "Não se calcula";

    private static readonly NumberFormatInfo Format = new() { NumberDecimalSeparator = "," };

    internal static string ValueOf(Fraction? value) => value is null ? NoValue : ((decimal)value.Numerator / (decimal)value.Denominator).ToString("0.00", Format);

    internal static string HiddenOf(Concealment why) => why is Concealment.Small ? ProgressScreen.TooSmall : HiddenAlong;

    /// <summary>Why no number of a measurement is shown, in a sentence.</summary>
    internal static string WithheldOf(Concealment why) => why is Concealment.Small
        ? "A medição cobre poucos itens."
        : "O andamento já mostrou quantos itens têm mais de uma leitura, e a diferença para os itens medidos é de poucos itens. Por isso nenhum número desta medição aparece.";

    /// <summary>Why the numbers of two campaigns are not put side by side, in one sentence; none when they can be.</summary>
    /// <param name="before">The earlier campaign.</param>
    /// <param name="campaign">The later one.</param>
    /// <param name="measured">The base of a measurement of the later one.</param>
    internal static string? NotCompared(NumberedCampaign before, NumberedCampaign campaign, MeasurementBase measured)
    {
        List<string> reasons = [.. MeasurementComparison.PreventedBy(before.MeasuredLike(measured), measured).Select(point => point switch
        {
            MeasurementPoint.Taxonomy => $"a taxonomia era a versão {before.TaxonomyVersion} e passou à {campaign.TaxonomyVersion}",
            MeasurementPoint.Unit => "a forma dos itens mudou",
            MeasurementPoint.Suggestion => "a sugestão na tela mudou",
            _ => "a forma de contar mudou",
        }).Distinct()];
        return reasons.Count == 0 ? null : $"as campanhas {before.Number} e {campaign.Number} não se comparam: {string.Join("; ", reasons)}.";
    }
}
