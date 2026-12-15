using Core.Host.Marking;
using Core.Host.Screens;

namespace Core.Host.Endpoints;

/// <summary>The form of annotation as the screen shows it: opened with a load of its own, which stays on the server, or given back as it was opened.</summary>
internal static class MarkingFormPage
{
    /// <summary>A form opened now for the person, the domain and the item given; none when the domain has no taxonomy loaded.</summary>
    internal static MarkingForm.View? Open(MarkingSources sources, ServedForm target)
    {
        if (sources is not { Marking: { } desk, Opened: { } forms } || desk.InForce.Of(target.Domain) is not { Taxonomy: var taxonomy })
        {
            return null;
        }

        var suggestion = desk.Mechanism.Suggest(taxonomy);
        var load = desk.Forms.Issue(target with { Suggestion = suggestion, Version = suggestion is null ? null : desk.Mechanism.Version });
        return new MarkingForm.View(target.Item ?? 0, taxonomy, forms.Open(target, load)) { Suggestion = suggestion };
    }
}
