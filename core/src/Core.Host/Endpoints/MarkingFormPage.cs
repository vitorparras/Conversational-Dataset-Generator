using Core.Host.Marking;
using Core.Host.Screens;

namespace Core.Host.Endpoints;

/// <summary>The form of annotation as the screen shows it: opened with a load of its own, which stays on the server, or given back as it was opened.</summary>
internal static class MarkingFormPage
{
    /// <summary>The form the page posted from already has, as it was opened, so that what was read under it counts for it; one opened now when that one is unknown or was recorded.</summary>
    internal static MarkingForm.View? Reopen(MarkingSources sources, ServedForm target, string? opening) =>
        opening is not null
        && sources is { Marking: { } desk, Opened: { } forms } && desk.InForce.Of(target.Domain) is { Taxonomy: var taxonomy }
        && forms.Of(opening, target) is { Recorded: false } opened && desk.Forms.Of(opened.Load, target) is { } served
            ? new MarkingForm.View(target.Item ?? 0, taxonomy, opening) { Suggestion = served.Suggestion, Read = served.Read, DraftCookie = target.DraftCookie }
            : Open(sources, target);

    /// <summary>A form opened now for the person, the domain and the item given; none when the domain has no taxonomy loaded.</summary>
    internal static MarkingForm.View? Open(MarkingSources sources, ServedForm target)
    {
        if (sources is not { Marking: { } desk, Opened: { } forms } || desk.InForce.Of(target.Domain) is not { Taxonomy: var taxonomy })
        {
            return null;
        }

        var suggestion = target.Suggests ? desk.Mechanism.Suggest(taxonomy) : null;
        var served = target with { Suggestion = suggestion, Version = suggestion is null ? null : desk.Mechanism.Version, Read = new ReadItems() };
        return new MarkingForm.View(target.Item ?? 0, taxonomy, forms.Open(target, desk.Forms.Issue(served))) { Suggestion = suggestion, Read = served.Read, DraftCookie = target.DraftCookie };
    }
}
