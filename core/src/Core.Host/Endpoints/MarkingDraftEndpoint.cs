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

    /// <summary>Keeps what was marked as the draft of the person on the item, after the recording given; none when the host keeps no draft or the domain has no taxonomy loaded. What is not
    /// kept stays under the opening of the form, at its level, for its next page to say it and to show the support as it was sent.</summary>
    internal static async Task<DraftOutcome?> KeepAsync(
        MarkingSources sources, ServedForm target, LevelMarks read, MarkingForm.Marked given, long? after, CancellationToken cancellationToken)
    {
        (read.Unkept, read.Support) = (true, given.Support);
        DraftOutcome? outcome = sources is { Drafts: { } drafts, Marking: { } marking } && marking.InForce.Of(target.Domain) is { Taxonomy: var taxonomy } && target.Item is { } item
            ? await drafts.KeepAsync(target.Domain, target.Reader, item, DraftOf(Fitting(given, taxonomy)) with { After = after }, cancellationToken)
            : null;
        if (outcome is null or DraftOutcome.Kept or DraftOutcome.Superseded)
        {
            read.Unkept = false;
        }

        if (outcome is DraftOutcome.Kept)
        {
            sources.Marking?.Forms.DraftHolds(target, given.Whole, given.Support);
        }

        return outcome;
    }

    /// <summary>Keeps what the form sent as the draft, the support with it, in its turn among the sendings of the person on the item, and never over a later one of
    /// its page; what comes after the recording of its own page, at the level recorded, is of no draft any more, and counts as kept.</summary>
    internal static Task<DraftOutcome?> KeepSentAsync(MarkingSources sources, ServedForm target, IFormCollection form, CancellationToken cancellationToken)
    {
        return sources.Opened is { } opened ? opened.KeepingAsync(target.Reader, target.Item, Keep) : Keep();
        Task<DraftOutcome?> Keep() => KeepInTurnAsync(sources, target, form, cancellationToken);
    }

    private static async Task<DraftOutcome?> KeepInTurnAsync(MarkingSources sources, ServedForm target, IFormCollection form, CancellationToken cancellationToken)
    {
        // A sending the page gave up while it waited, for a later one to go in its place, must not be kept over that one.
        cancellationToken.ThrowIfCancellationRequested();
        var read = ReadOf(sources, target, form);
        var place = DraftOrder.PlaceOf(form[MarkingForm.OrderField]);
        if (place is not null)
        {
            read.Orders.Arrivals.Add(place);
        }

        if (sources.Marking?.InForce.Of(target.Domain) is not { Taxonomy: var taxonomy })
        {
            return null;
        }

        var given = MarkingFormPost.GivenOf(form, taxonomy);
        return sources.Opened?.Of(form[MarkingForm.OpeningField].ToString(), target)?.RecordedWhole == given.Whole
            ? DraftOutcome.Kept
            : (await DraftJoin.JoinedAsync(sources, target, new(place, read, given, MarkingSupport.SentOf(form)) { Cut = read }, cancellationToken)).Outcome;
    }

    // An opening lost in a restart, or past its term, still has its sendings ordered with the ones of the other forms of the person, and takes no mark of theirs away.
    private static ReadItems ReadOf(MarkingSources sources, ServedForm target, IFormCollection form)
    {
        if (MarkingSupport.ReadOf(sources, target, form) is { } known)
        {
            return known;
        }

        var read = new ReadItems { Orders = sources.Marking?.Forms.OrdersOf(target) ?? new() };
        read.Shows(MarkingForm.Marked.Nothing);
        return read;
    }

    /// <summary>The form with the draft of the person in it, the one on its way included, when there is one with something the taxonomy in force still has; as it was otherwise. A form shown
    /// before stays at its level, and one shown now takes the draft of the level asked, or else the one kept last, of either. The support of a sending that was not kept stands in the place of the one of the draft.</summary>
    internal static async Task<MarkingForm.View?> ResumedAsync(MarkingSources sources, ServedForm target, MarkingForm.View? form, bool? asked, CancellationToken cancellationToken)
    {
        if (form is null || sources.Drafts is not { } drafts)
        {
            return form;
        }

        await (sources.Opened?.KeptAsync(target, cancellationToken) ?? Task.CompletedTask);
        var held = await drafts.OfAsync(target.Domain, target.Reader, form.Item, cancellationToken);
        var whole = form.Read.Of(form.Read.Whole).Showed is null && held is [{ } last, ..] ? (held.FirstOrDefault(one => one.Whole == asked) ?? last).Whole : form.Read.Whole;
        foreach (var level in (bool[])[false, true])
        {
            if (!form.Read.Of(level).Unkept)
            {
                form.Read.Of(level).Support = held.FirstOrDefault(one => one.Whole == level)?.Support;
            }
        }

        var (draft, read) = (held.FirstOrDefault(one => one.Whole == whole), form.Read.Of(whole));
        form = form with { Unkept = read.Unkept, Apart = ApartOf(held, whole, form.InForce) };
        var marked = Fitting(draft is null ? MarkingForm.Marked.Nothing : MarkedOf(draft), form.InForce) with { Support = read.Support };
        if (read.Unkept)
        {
            marked = marked with { Whole = whole };
        }

        return marked.Whole || IsMarked(marked)
            ? await MarkingSupport.CheckedAsync(sources, target, form with { Given = marked, ResumedFrom = draft?.SavedAt }, cancellationToken)
            : form;
    }

    /// <summary>The other level than the one shown, when its draft has something marked the taxonomy in force still has; otherwise none.</summary>
    internal static bool? ApartOf(IEnumerable<AnnotationDraft> held, bool whole, Taxonomy inForce) =>
        held.FirstOrDefault(one => one.Whole != whole) is { } apart && IsMarked(Fitting(MarkedOf(apart), inForce)) ? apart.Whole : null;

    // The level alone marks nothing.
    private static bool IsMarked(MarkingForm.Marked marked) =>
        marked is not { Choices.Count: 0, Principal: null, Axes.Count: 0, Undecided: false, Reason: null, Support: null };

    // The page waits for no answer, so what was kept answers with no body.
    private static async Task<IResult> PutAsync(long id, HttpContext context, [AsParameters] MarkingSources sources)
    {
        if (sources is not { Desk: { } desk, Marking: { } marking, Opened: { } opened })
        {
            return ScreenResult.Unavailable(context);
        }

        // The turn is taken before anything else is waited for, once the gate has the body, so that the page asked next finds this sending on its way.
        return id > 0 && RequestReader.SessionOf(context) is { } reader ? await opened.KeepingAsync(reader, id, () => InTurnAsync(reader)) : ScreenResult.NotFound(context);

        async Task<IResult> InTurnAsync(long person)
        {
            var active = await ActiveDomain.OfAsync(context, desk.DomainIdOfAsync);
            if (active is not { Id: var domain } || await RequestReader.FormAsync(context) is not { } form || marking.InForce.Of(domain) is null)
            {
                return ScreenResult.NotFound(context);
            }

            switch (await KeepInTurnAsync(sources, new ServedForm(person, domain, id), form, context.RequestAborted))
            {
                case DraftOutcome.Kept or DraftOutcome.Superseded:
                    return Results.NoContent();
                case DraftOutcome.NotAssigned:
                    await ScreenGate.RefusedAsync(context, AccessRefusal.NotReached);
                    return ScreenResult.NotFound(context);
                default:
                    return ScreenResult.Unavailable(context);
            }
        }
    }

    /// <summary>Only what the taxonomy has, in its order and once each: what a page of another version, or no page, sent is left out.</summary>
    internal static MarkingForm.Marked Fitting(MarkingForm.Marked given, Taxonomy inForce) =>
        new(
            [.. inForce.Categories.Select(category => category.Id).Where(id => given.Choices.Contains(id, StringComparer.Ordinal))],
            given.Principal == MarkingForm.Tie || inForce.Categories.Any(category => category.Id == given.Principal) ? given.Principal : null,
            inForce.Axes
                .Where(axis => given.Axes.TryGetValue(axis.Id, out var value) && axis.Values.Any(one => one.Id == value))
                .ToDictionary(axis => axis.Id, axis => given.Axes[axis.Id], StringComparer.Ordinal))
        {
            Undecided = given.Undecided,
            Reason = inForce.UndecidedReasons.FirstOrDefault(reason => reason.Id == given.Reason)?.Id,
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

    internal static MarkingForm.Marked MarkedOf(AnnotationDraft draft) =>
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
