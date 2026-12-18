using System.Globalization;
using Core.Persistence.Content.Campaigning;
using Microsoft.Extensions.Primitives;

namespace Core.Host.Campaigning;

/// <summary>The declaration of a campaign as the form sent it: given back as typed when it is refused, and carried by the page that reviews it, so that what opens is what was read.</summary>
public sealed class CampaignTyped
{
    internal const string FormField = "forma";
    internal const string PeopleField = "quem";
    internal const string PairField = "dupla";
    internal const string FloorField = "piso";
    internal const string RepeatField = "volta";
    internal const string DaysField = "dias";
    internal const string CountsField = "divergencia";
    internal const string SuggestionField = "sugestao";
    internal const string StopField = "termina";
    internal const string StopOnField = "termina-em";

    internal const string Categories = "categorias";
    internal const string Principal = "principal";
    internal const string Axes = "dimensoes";
    internal const string Yes = "sim";
    internal const string No = "nao";
    internal const string AllDecided = "todos-decididos";
    internal const string OnDate = "data";

    private static readonly string[] Fields =
        [FormField, PeopleField, PairField, FloorField, RepeatField, DaysField, CountsField, SuggestionField, StopField, StopOnField];

    private readonly Dictionary<string, StringValues> sent;

    private CampaignTyped(Dictionary<string, StringValues> sent) => this.sent = sent;

    /// <summary>Everything sent, field by field, for the page that carries it to the opening.</summary>
    internal IEnumerable<KeyValuePair<string, string>> Kept =>
        sent.SelectMany(typed => typed.Value.OfType<string>().Select(value => KeyValuePair.Create(typed.Key, value)));

    /// <summary>What was typed in the field; nothing when it was not sent.</summary>
    internal string? this[string field] => sent.TryGetValue(field, out var values) ? values.ToString() : null;

    /// <summary>The declaration the form sent, with none of what else came with it.</summary>
    internal static CampaignTyped Of(IFormCollection form) =>
        new(Fields.Where(form.ContainsKey).ToDictionary(field => field, field => form[field], StringComparer.Ordinal));

    /// <summary>Whether the choice was made in the field.</summary>
    internal bool Has(string field, string choice) => sent.TryGetValue(field, out var values) && values.Contains(choice, StringComparer.Ordinal);

    /// <summary>What was declared; what was left out, or is not what the field asks, is null.</summary>
    internal CampaignDeclaration Declared()
    {
        CampaignStop? stop = this[StopField] switch { AllDecided => CampaignStop.AllDecided, OnDate => CampaignStop.OnDate, _ => null };
        return new CampaignDeclaration
        {
            Form = this[FormField],
            People = [.. People()],
            PairPercent = Whole(PairField),
            FloorPercent = Hundredths(this[FloorField]),
            RepeatPercent = Whole(RepeatField),
            RepeatDays = Whole(DaysField),
            CountsCategories = Has(CountsField, Categories),
            CountsPrincipal = Has(CountsField, Principal),
            CountsAxes = Has(CountsField, Axes),
            Suggestion = this[SuggestionField] switch { Yes => true, No => false, _ => null },
            Stop = stop,
            StopOn = stop is CampaignStop.OnDate && DateOnly.TryParseExact(this[StopOnField], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null,
        };
    }

    // What is not a number names nobody, and is refused as somebody who does not annotate.
    private IEnumerable<long> People() => !sent.TryGetValue(PeopleField, out var chosen)
        ? []
        : chosen.Select(person => long.TryParse(person, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0);

    private int? Whole(string field) => int.TryParse(this[field], NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var typed) ? typed : null;

    private static int? Hundredths(string? typed) =>
        decimal.TryParse(typed?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var floor) && floor <= 1 && decimal.IsInteger(floor * 100)
            ? (int)(floor * 100)
            : null;
}
