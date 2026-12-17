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
    /// kept stays under the opening of the form, for its next page to say it and to show the support as it was sent.</summary>
    internal static async Task<DraftOutcome?> KeepAsync(
        MarkingSources sources, ServedForm target, ReadItems read, MarkingForm.Marked given, long? after, CancellationToken cancellationToken)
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
            sources.Marking?.Forms.DraftHolds(target, given.Support);
        }

        return outcome;
    }

    /// <summary>The last annotation the person recorded of what the form marks, which its draft is kept after.</summary>
    internal static async Task<long?> LastRecordedAsync(MarkingSources sources, ServedForm target, MarkingForm.Marked given, CancellationToken cancellationToken) =>
        sources.Drafts is { } drafts && target.Item is { } item ? await drafts.LastRecordedAsync(target.Domain, target.Reader, item, given.Whole, cancellationToken) : null;

    /// <summary>Keeps what the form sent as the draft, the support with it, in its turn among the sendings of the person on the item, and never over a later one of
    /// its page; what comes after the recording of its own page is of no draft any more, and counts as kept.</summary>
    internal static Task<DraftOutcome?> KeepSentAsync(MarkingSources sources, ServedForm target, IFormCollection form, CancellationToken cancellationToken)
    {
        return sources.Opened is { } opened ? opened.KeepingAsync(target.Reader, target.Item, Keep) : Keep();
        Task<DraftOutcome?> Keep() => KeepInTurnAsync(sources, target, form, cancellationToken);
    }

    private static async Task<DraftOutcome?> KeepInTurnAsync(MarkingSources sources, ServedForm target, IFormCollection form, CancellationToken cancellationToken)
    {
        // A sending the page gave up while it waited, for a later one to go in its place, must not be kept over that one.
        cancellationToken.ThrowIfCancellationRequested();
        if (sources.Opened?.Of(form[MarkingForm.OpeningField].ToString(), target) is { Recorded: true })
        {
            return DraftOutcome.Kept;
        }

        if (sources.Marking?.InForce.Of(target.Domain) is not { Taxonomy: var taxonomy })
        {
            return null;
        }

        var read = MarkingSupport.ReadOf(sources, target, form) ?? new ReadItems();
        var (given, sent) = (MarkingFormPost.GivenOf(form, taxonomy), MarkingSupport.SentOf(form));
        var taken = read.Order.Take(DraftOrder.PlaceOf(form[MarkingForm.OrderField]), read, given, sent.Seen);

        // A late sending is added to the opening whose marks stand, which may be of a page opened after its own.
        var standing = taken.Read;
        var earlier = standing.Unkept;
        if (taken.Recorded || (taken is { Late: true, Seen.Count: 0 } && !earlier))
        {
            return DraftOutcome.Kept;
        }

        (given, sent) = (taken.Given, sent with { Seen = taken.Seen });

        // Remembered before the database is asked, which may not answer: the page counts this sending as delivered.
        (standing.Unkept, standing.Support) = (true, MarkingSupport.Merged(standing.Support, read, sent));

        // Read before the support kept, which a recording meanwhile takes with the draft.
        var after = await LastRecordedAsync(sources, target, given, cancellationToken);
        var support = earlier ? standing.Support : MarkingSupport.Merged(await MarkingSupport.DraftedAsync(sources, target, cancellationToken), read, sent);
        return await KeepAsync(sources, target, standing, given with { Support = support }, after, cancellationToken);
    }

    /// <summary>The form with the draft of the person in it, the one on its way included, when there is one with something the taxonomy in force still has; as it was otherwise. The support
    /// of a sending that was not kept stands in the place of the one of the draft.</summary>
    internal static async Task<MarkingForm.View?> ResumedAsync(MarkingSources sources, ServedForm target, MarkingForm.View? form, CancellationToken cancellationToken)
    {
        if (form is null || sources.Drafts is not { } drafts)
        {
            return form;
        }

        await (sources.Opened?.KeptAsync(target, cancellationToken) ?? Task.CompletedTask);
        form = form with { Unkept = form.Read.Unkept };
        var draft = await drafts.OfAsync(target.Domain, target.Reader, form.Item, cancellationToken);
        var marked = Fitting(draft is null ? MarkingForm.Marked.Nothing : MarkedOf(draft), form.InForce);
        if (form.Read.Unkept)
        {
            marked = marked with { Support = form.Read.Support };
        }
        else
        {
            form.Read.Support = marked.Support;
        }

        return marked is { Choices.Count: 0, Principal: null, Axes.Count: 0, Undecided: false, Reason: null, Whole: false, Support: null }
            ? form
            : await MarkingSupport.CheckedAsync(sources, target, form with { Given = marked, ResumedFrom = draft?.SavedAt }, cancellationToken);
    }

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

    // Only what the taxonomy has, in its order and once each: what a page of another version, or no page, sent is left out.
    private static MarkingForm.Marked Fitting(MarkingForm.Marked given, Taxonomy inForce) =>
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
