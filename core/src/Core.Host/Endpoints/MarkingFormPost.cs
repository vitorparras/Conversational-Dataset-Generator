using Core.Annotation;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content;

namespace Core.Host.Endpoints;

/// <summary>
/// The form of annotation posted: the opening the page carries gives the load kept on the server, the core judges what was marked, and the same page sent again records nothing more.
/// What is refused comes back as it was marked, naming what is wrong.
/// </summary>
internal static class MarkingFormPost
{
    /// <summary>Records what the form posted for the person, the domain and the item given; none when the host has nothing to record with.</summary>
    internal static async Task<Posted?> RecordAsync(MarkingSources sources, ServedForm target, IFormCollection form)
    {
        if (sources is not { Desk: { } reading, Marking: { } desk, Opened: { } forms, Store: { } store, Queue: { } queue }
            || desk.InForce.Of(target.Domain) is not { Taxonomy: var taxonomy })
        {
            return null;
        }

        var (given, conflicts) = await AgainstAsync(sources, target, form, taxonomy);
        var opening = form[MarkingForm.OpeningField].ToString();
        if (forms.Of(opening, target) is not { } opened)
        {
            return Expired(sources, target, given);
        }

        // A second click aborts the first request of the browser: the recording both share must not be cancelled with it.
        var before = opened.Recorded;
        var parts = new MarkingParts(store, queue, reading, desk.Forms, taxonomy) { Support = given.Undecided ? null : given.Support };
        var marked = given.Whole ? target with { Item = null, Batch = target.Material } : target;
        var content = ContentOf(given);
        var unfit = before && !IsMalformed(form) ? MarkingForm.Problem.None : UnfitOf(form, target, given, conflicts);
        var answer = unfit == MarkingForm.Problem.None
            ? await opened.RecordOnceAsync(
                content,
                EndingTheDraft(forms, desk.Forms, target, given.Whole, opened.Load, sources.Log, () => MarkingRecording.RecordAsync(parts, marked, AskedOf(form, marked, given) with { Load = opened.Load }, CancellationToken.None)))
            : null;

        if (answer is { Result.Outcome: AnnotationOutcome.Recorded, Row: { } row } && !(opened.Content == content && HoldsSupport(row, given, MarkingSupport.ReadOf(sources, target, form), form)))
        {
            return Another(sources, target, given, row);
        }

        return (answer is null ? unfit : ProblemOf(answer)) switch
        {
            MarkingForm.Problem.None when answer?.Result?.Outcome == AnnotationOutcome.Recorded => new Posted(before ? WorkListScreen.Outcome.Before : WorkListScreen.Outcome.Now, null),
            MarkingForm.Problem.None => new Posted(null, null),
            MarkingForm.Problem.Expired => Expired(sources, target, given),
            var problem and (MarkingForm.Problem.OtherPageMarked or MarkingForm.Problem.OtherCampaign) => UnderAnother(sources, target, given, form, problem),
            var problem when desk.Forms.Of(opened.Load, target) is { } served =>
                new Posted(null, new MarkingForm.View(target.Item ?? 0, taxonomy, opening) { Suggestion = served.Suggestion, Read = served.Read, DraftCookie = target.DraftCookie, Given = given, Refused = problem }),
            _ => Expired(sources, target, given),
        };
    }

    /// <summary>What the form given marks, when the person opened it in a campaign that is not the one open now, where it records nothing; none of any other form.</summary>
    internal static async Task<MarkingForm.View?> OfAnotherCampaignAsync(MarkingSources sources, ServedForm target, IFormCollection form)
    {
        var opening = form[MarkingForm.OpeningField].ToString();
        if (sources is not { Marking: { } desk, Opened: { } forms } || desk.InForce.Of(target.Domain) is not { Taxonomy: var taxonomy }
            || forms.Of(opening, target) is not { } opened || desk.Forms.Of(opened.Load, target) is not { } served || served.Campaign == target.Campaign)
        {
            return null;
        }

        var (given, _) = await AgainstAsync(sources, target, form, taxonomy);
        return new MarkingForm.View(target.Item ?? 0, taxonomy, opening) { Given = given, Refused = MarkingForm.Problem.OtherCampaign };
    }

    /// <summary>The recording given, which, once it records, ends the draft of the level recorded in the turn of its sendings, which the page asked next waits for; the recording does not
    /// wait for one held on the way. The opening runs it once, so the same page sent again does not end a draft begun since, and the form it ends from is taken before it records, so that a
    /// load lost meanwhile still ends it.</summary>
    internal static Func<Task<MarkingAnswer>> EndingTheDraft(OpenedForms forms, MarkingForms drafts, ServedForm target, bool whole, string load, ILogger? log, Func<Task<MarkingAnswer>> record)
    {
        var recorded = drafts.Of(load, target)?.Read;
        return async () =>
        {
            var answer = await record();
            if (answer is { Result.Outcome: AnnotationOutcome.Recorded })
            {
                _ = LoggedAsync(
                    forms.KeepingAsync(target.Reader, target.Item, () =>
                    {
                        drafts.DraftEnded(target, whole, recorded);
                        return Task.FromResult(true);
                    }),
                    log);
            }

            return answer;
        };
    }

    /// <summary>Waits for the end of a draft, which nothing else waits for, telling the log of a failure only its type.</summary>
    internal static async Task LoggedAsync(Task ending, ILogger? log)
    {
        try
        {
            await ending;
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure))
        {
            log?.DraftNotEnded(failure.GetType().FullName ?? failure.GetType().Name);
        }
    }

    private static Posted Expired(MarkingSources sources, ServedForm target, MarkingForm.Marked given) =>
        new(null, MarkingFormPage.Open(sources, target) is { } opened ? opened with { Given = given, Refused = MarkingForm.Problem.Expired } : null);

    // The page recorded another annotation before, or at once, in another tab: what came now goes back under a new opening, beside the one recorded. A decision on the item is never shown
    // again, and the item takes no other.
    private static Posted Another(MarkingSources sources, ServedForm target, MarkingForm.Marked given, AnnotationRow recorded)
    {
        var ofItem = recorded.BatchId is null;
        if (ofItem && !given.Whole)
        {
            return new(WorkListScreen.Outcome.Before, null);
        }

        var shown = ofItem ? null : recorded;
        return new(null, MarkingFormPage.Open(sources, target) is { } opened
            ? opened with { Given = given, Refused = MarkingForm.Problem.AnotherRecorded, Recorded = shown }
            : null);
    }

    // Under a new opening, since the same page sent again by a reload still goes on from what it had shown, and one of another campaign never records in this one; what was read under the old
    // one was read by the same person.
    private static Posted UnderAnother(MarkingSources sources, ServedForm target, MarkingForm.Marked given, IFormCollection form, MarkingForm.Problem refused)
    {
        if (MarkingFormPage.Open(sources, target) is not { } opened)
        {
            return new(null, null);
        }

        if (MarkingSupport.ReadOf(sources, target, form) is { } before)
        {
            opened.Read.Add(before.Snapshot());
            opened.Read.Block = before.Block;
        }

        return new(null, opened with { Given = given, Refused = refused });
    }

    // What the form marks with the support as it stands, and whether what stands has marks its page never showed, sent by another page of the person.
    private static async Task<(MarkingForm.Marked Given, bool Conflicts)> AgainstAsync(MarkingSources sources, ServedForm target, IFormCollection form, Taxonomy inForce)
    {
        var (read, given, sent) = (MarkingSupport.ReadOf(sources, target, form), GivenOf(form, inForce), MarkingSupport.SentOf(form));
        var (level, showed) = (read?.Of(given.Whole), read?.ShowedAt(given.Whole));
        var asked = DraftJoin.HeldAsync(sources, target, CancellationToken.None);
        await ((Task)asked).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!asked.IsCompletedSuccessfully && level is { Unkept: true })
        {
            return (given with { Support = MarkingSupport.Merged(Carried(level.Support), read, sent) }, false);
        }

        var held = await asked;
        var draft = held.Of(given.Whole);
        var standing = level?.Order.StandingAt(held.Recordings, draft is not null);
        var holder = standing?.Read ?? level;
        var kept = Carried(holder is { Unkept: true } ? holder.Support : draft?.Support);
        given = given with { Support = MarkingSupport.Merged(kept, read, sent) };
        if (standing is null || showed is null)
        {
            return (given, false);
        }

        var shown = MarkingSupport.Merged(showed.Support, read, sent);
        var joined = MarkingSupport.Merged(kept, read, sent with { Before = MarkingSupport.PiecesOf(showed) });
        return (given, !MarkingSupport.SamePieces(joined, shown) || !MarkingJoin.Same(Fitted(MarkingJoin.Of(showed, given, standing.Given)), Fitted(given)));
        MarkingForm.Marked Fitted(MarkingForm.Marked marked) => MarkingDraftEndpoint.Fitting(marked, inForce);
        string? Carried(string? support) => MarkingSupport.Carried(support, level?.Showed, showed);
    }

    // No page sends more than one reason, nor any other value of the option of not deciding.
    private static bool IsMalformed(IFormCollection form) =>
        form[MarkingForm.ReasonField].Count > 1 || (form.ContainsKey(MarkingForm.UndecidedField) && form[MarkingForm.UndecidedField] != MarkingForm.UndecidedValue);

    // A page already recorded was judged when it was.
    private static MarkingForm.Problem UnfitOf(IFormCollection form, ServedForm target, MarkingForm.Marked given, bool conflicts)
    {
        if (IsMalformed(form))
        {
            return MarkingForm.Problem.Unfit;
        }

        return conflicts ? MarkingForm.Problem.OtherPageMarked : SupportProblemOf(target, given);
    }

    // Of an item the support is a piece of it; of the material, of any of its items.
    private static MarkingForm.Problem SupportProblemOf(ServedForm target, MarkingForm.Marked given)
    {
        var marks = AnnotationSupport.Of(given.Undecided ? null : given.Support);
        if (!given.Whole && marks.Any(mark => mark.ItemId != target.Item))
        {
            return MarkingForm.Problem.SupportOutside;
        }

        return marks.Count > MarkingSupport.Most ? MarkingForm.Problem.SupportTooLong : MarkingForm.Problem.None;
    }

    // What tells two sendings of a page apart, but for the support, which the page sends by the block it shows.
    private static string ContentOf(MarkingForm.Marked given) => given.Undecided
        ? string.Join('\n', given.Whole, given.Reason)
        : string.Join('\n', [$"{given.Whole}", .. given.Choices.Order(StringComparer.Ordinal), $"={given.Principal}", .. given.Axes.OrderBy(axis => axis.Key, StringComparer.Ordinal).Select(axis => $"{axis.Key}/{axis.Value}")]);

    // Whether the annotation recorded has the support this sending marks: put over it, the marks of the block shown change nothing.
    private static bool HoldsSupport(AnnotationRow recorded, MarkingForm.Marked given, ReadItems? read, IFormCollection form) =>
        given.Undecided || MarkingSupport.Merged(recorded.Support, read, MarkingSupport.SentOf(form)) == recorded.Support;

    /// <summary>What the form carries as marked, judged by nothing; the axes are the ones of the taxonomy in force.</summary>
    internal static MarkingForm.Marked GivenOf(IFormCollection form, Taxonomy inForce)
    {
        var axes = inForce.Axes.Select(axis => (axis.Id, Value: form[MarkingForm.AxisFieldOf(axis.Id)].ToString())).Where(axis => axis.Value.Length > 0);
        return new MarkingForm.Marked(Sent(form, MarkingForm.ChoiceField), Sent(form, MarkingForm.PrincipalField).FirstOrDefault(), axes.ToDictionary(axis => axis.Id, axis => axis.Value, StringComparer.Ordinal))
        {
            Undecided = form[MarkingForm.UndecidedField] == MarkingForm.UndecidedValue,
            Reason = Sent(form, MarkingForm.ReasonField).FirstOrDefault(),
            Whole = form[MarkingForm.LevelField] == MarkingForm.WholeLevel,
        };
    }

    private static AnnotationRequest AskedOf(IFormCollection form, ServedForm target, MarkingForm.Marked given)
    {
        if (given.Undecided)
        {
            // The reason goes even when none was chosen: the core refuses the empty one as it does any the version does not have.
            return new AnnotationRequest { Item = target.Item, Conversation = target.Batch, Undecided = given.Reason ?? "" };
        }

        var principals = Sent(form, MarkingForm.PrincipalField);
        return new AnnotationRequest
        {
            Item = target.Item,
            Conversation = target.Batch,
            Categories = given.Choices,
            Principals = [.. principals.Where(principal => principal != MarkingForm.Tie)],
            Tie = principals.Contains(MarkingForm.Tie, StringComparer.Ordinal),
            Axes = given.Axes,
        };
    }

    private static List<string> Sent(IFormCollection form, string field) => [.. form[field].OfType<string>().Where(value => value.Length > 0)];

    private static MarkingForm.Problem ProblemOf(MarkingAnswer answer) => answer switch
    {
        { Defect: AnnotationDefect.NoCategory } => MarkingForm.Problem.NothingMarked,
        { Defect: AnnotationDefect.PrincipalMissing } => MarkingForm.Problem.PrincipalMissing,
        { Defect: AnnotationDefect.PrincipalOutside } => MarkingForm.Problem.PrincipalOutside,
        { Defect: AnnotationDefect.TieWithOneCategory } => MarkingForm.Problem.TieOfOne,
        { Defect: AnnotationDefect.AxisWithoutValue } => MarkingForm.Problem.AxisWithoutValue,
        { Defect: AnnotationDefect.UnknownReason } => MarkingForm.Problem.ReasonMissing,
        { Defect: AnnotationDefect.LoadRefused } => MarkingForm.Problem.Expired,
        { Defect: not null } => MarkingForm.Problem.Unfit,
        { Result.Outcome: AnnotationOutcome.Recorded or AnnotationOutcome.ItemNotFound } => MarkingForm.Problem.None,
        { Result.Outcome: AnnotationOutcome.TextChanged } => MarkingForm.Problem.SupportChanged,
        { Result.Outcome: AnnotationOutcome.NotRecorded } => MarkingForm.Problem.NotRecorded,
        { Result.Outcome: AnnotationOutcome.NoOpenCampaign } => MarkingForm.Problem.NoCampaign,
        { Result.Outcome: AnnotationOutcome.OtherCampaign } => MarkingForm.Problem.OtherCampaign,
        { Result.Outcome: AnnotationOutcome.SpanRequired } => MarkingForm.Problem.SpanMissing,
        _ => throw new InvalidOperationException($"The recording ended in {answer.Result?.Outcome}, which a form of the screen never asks for."),
    };

    /// <summary>What became of the form posted: recorded now or by an earlier sending, or the form to give back; neither when the item is no longer of the person.</summary>
    internal sealed record Posted(WorkListScreen.Outcome? Recorded, MarkingForm.View? Refused);
}
