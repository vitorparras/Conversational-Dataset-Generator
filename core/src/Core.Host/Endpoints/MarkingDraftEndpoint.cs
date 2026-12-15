using Core.Annotation;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content.Drafting;
using Core.Persistence.People;

namespace Core.Host.Endpoints;

/// <summary>
/// The draft of the form of annotation: what the page sends in the background at each change is kept for who marked it, and comes back when they open the item again. It is judged by
/// nothing but the taxonomy in force, whose identifiers alone are kept and given back, and it records no annotation.
/// </summary>
internal static class MarkingDraftEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints) =>
        _ = endpoints.MapPut(ScreenPaths.MarkingDraft, PutAsync).WithMetadata(ScreenAccess.Unlisted(PersonFunctions.Annotation));

    /// <summary>Keeps what was marked as the draft of the person on the item; none when the host keeps no draft or the domain has no taxonomy loaded.</summary>
    internal static async Task<DraftOutcome?> KeepAsync(MarkingSources sources, ServedForm target, MarkingForm.Marked given, CancellationToken cancellationToken) =>
        sources is { Drafts: { } drafts, Marking: { } marking } && marking.InForce.Of(target.Domain) is { Taxonomy: var taxonomy } && target.Item is { } item
            ? await drafts.KeepAsync(target.Domain, target.Reader, item, DraftOf(Fitting(given, taxonomy)), cancellationToken)
            : null;

    /// <summary>Keeps what the form sent as the draft, the support with it; what comes after the recording of its own page is of no draft any more, and counts as kept.</summary>
    internal static async Task<DraftOutcome?> KeepSentAsync(MarkingSources sources, ServedForm target, IFormCollection form, CancellationToken cancellationToken)
    {
        if (sources.Opened?.Of(form[MarkingForm.OpeningField].ToString(), target) is { Recorded: true })
        {
            return DraftOutcome.Kept;
        }

        return sources.Marking?.InForce.Of(target.Domain) is { Taxonomy: var taxonomy }
            ? await KeepAsync(sources, target, MarkingFormPost.GivenOf(form, taxonomy) with { Support = await MarkingSupport.SentAsync(sources, target, form, cancellationToken) }, cancellationToken)
            : null;
    }

    /// <summary>The form with the draft of the person in it, when there is one with something the taxonomy in force still has; as it was otherwise.</summary>
    internal static async Task<MarkingForm.View?> ResumedAsync(MarkingSources sources, ServedForm target, MarkingForm.View? form, CancellationToken cancellationToken)
    {
        if (form is null || sources.Drafts is not { } drafts || await drafts.OfAsync(target.Domain, target.Reader, form.Item, cancellationToken) is not { } draft)
        {
            return form;
        }

        var marked = Fitting(MarkedOf(draft), form.InForce);
        return marked is { Choices.Count: 0, Principal: null, Axes.Count: 0, Undecided: false, Reason: null, Whole: false, Support: null }
            ? form
            : await MarkingSupport.CheckedAsync(sources, target, form with { Given = marked, ResumedFrom = draft.SavedAt }, cancellationToken);
    }

    // The page waits for no answer, so what was kept answers with no body.
    private static async Task<IResult> PutAsync(long id, HttpContext context, [AsParameters] MarkingSources sources)
    {
        if (sources is not { Desk: { } desk, Marking: { } marking, Opened: not null })
        {
            return ScreenResult.Unavailable(context);
        }

        var active = await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync);
        if (id <= 0 || active is not { Id: var domain } || RequestReader.SessionOf(context) is not { } reader || await RequestReader.FormAsync(context) is not { } form
            || marking.InForce.Of(domain) is null)
        {
            return ScreenResult.NotFound(context);
        }

        switch (await KeepSentAsync(sources, new ServedForm(reader, domain, id), form, context.RequestAborted))
        {
            case DraftOutcome.Kept:
                return Results.NoContent();
            case DraftOutcome.NotAssigned:
                await ScreenGate.RefusedAsync(context, AccessRefusal.NotReached);
                return ScreenResult.NotFound(context);
            default:
                return ScreenResult.Unavailable(context);
        }
    }

    // Only what the taxonomy has, in its order and once each: what a page of another version, or no page, sent is left out.
    private static MarkingForm.Marked Fitting(MarkingForm.Marked given, Taxonomy inForce) =>
        new(
            [.. inForce.Categories.Select(category => category.Id).Where(id => given.Choices.Contains(id, StringComparer.Ordinal))],
            given.Principal == MarkingForm.Tie || inForce.Categories.Any(category => category.Id == given.Principal) ? given.Principal : null,
            inForce.Axes
                .Where(axis => given.Axes.TryGetValue(axis.Id, out var value) && axis.Values.Contains(value, StringComparer.Ordinal))
                .ToDictionary(axis => axis.Id, axis => given.Axes[axis.Id], StringComparer.Ordinal))
        {
            Undecided = given.Undecided,
            Reason = inForce.UndecidedReasons.FirstOrDefault(reason => reason == given.Reason),
            Whole = given.Whole,
            Support = given.Support,
        };

    private static AnnotationDraft DraftOf(MarkingForm.Marked marked) => new()
    {
        Whole = marked.Whole,
        Support = marked.Support,
        Undecided = marked.Undecided,
        Reason = marked.Reason,
        Categories = Lines(marked.Choices),
        Principal = marked.Principal == MarkingForm.Tie ? null : marked.Principal,
        PrincipalTied = marked.Principal == MarkingForm.Tie,
        AxisValues = Lines(marked.Axes.Select(axis => $"{axis.Key}/{axis.Value}")),
    };

    private static MarkingForm.Marked MarkedOf(AnnotationDraft draft) =>
        new(
            draft.Categories?.Split('\n') ?? [],
            draft.PrincipalTied ? MarkingForm.Tie : draft.Principal,
            (draft.AxisValues?.Split('\n') ?? []).Select(line => line.Split('/')).ToDictionary(parts => parts[0], parts => parts[1], StringComparer.Ordinal))
        {
            Undecided = draft.Undecided,
            Reason = draft.Reason,
            Whole = draft.Whole,
            Support = draft.Support,
        };

    private static string? Lines(IEnumerable<string> values) => string.Join('\n', values) is { Length: > 0 } lines ? lines : null;
}
