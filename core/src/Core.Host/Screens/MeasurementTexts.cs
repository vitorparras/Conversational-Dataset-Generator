using System.Globalization;
using Core.Agreement;
using Core.Persistence.Content.Measuring;

namespace Core.Host.Screens;

/// <summary>The words the screens of the agreement share: a value, a result that is not shown, and why two campaigns are not put side by side.</summary>
internal static class MeasurementTexts
{
    internal const string SmallBase = "Base pequena";

    /// <summary>What a result shows with nothing to compare, or when chance alone gives full agreement.</summary>
    internal const string NoValue = "Não se calcula";

    private static readonly NumberFormatInfo Format = new() { NumberDecimalSeparator = "," };

    internal static string ValueOf(Fraction? value)
    {
        if (value is null)
        {
            return NoValue;
        }

        // Only what is whole is shown as one: what rounding would take there stays below.
        var exact = (decimal)value.Numerator / (decimal)value.Denominator;
        return (exact < 1 ? Math.Min(exact, 0.99m) : exact).ToString("0.00", Format);
    }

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
