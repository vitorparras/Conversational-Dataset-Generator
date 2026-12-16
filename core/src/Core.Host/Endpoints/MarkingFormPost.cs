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
        if (sources is not { Desk: { } reading, Marking: { } desk, Opened: { } forms, Store: { } store, Assignments: { } assignments }
            || desk.InForce.Of(target.Domain) is not { Taxonomy: var taxonomy })
        {
            return null;
        }

        var given = GivenOf(form, taxonomy) with { Support = await MarkingSupport.SentAsync(sources, target, form, CancellationToken.None) };
        var opening = form[MarkingForm.OpeningField].ToString();
        if (forms.Of(opening, target) is not { } opened)
        {
            return Expired(sources, target, given);
        }

        if (opened.Recorded)
        {
            return new Posted(MarkingScreen.Outcome.Before, null);
        }

        // Of an item the support is a piece of it; of the material, of any of its items.
        var marks = AnnotationSupport.Of(given.Undecided ? null : given.Support);
        var outside = !given.Whole && marks.Any(mark => mark.ItemId != target.Item);

        // A second click aborts the first request of the browser: the recording both share must not be cancelled with it.
        var parts = new MarkingParts(store, assignments, reading, desk.Forms, taxonomy) { Support = given.Undecided ? null : given.Support };
        var marked = given.Whole ? target with { Item = null, Batch = target.Material } : target;
        var answer = outside || marks.Count > MarkingSupport.Most ? null : await opened.RecordOnceAsync(() => MarkingRecording.RecordAsync(parts, marked, AskedOf(form, marked, given) with { Load = opened.Load }, CancellationToken.None));
        var unfit = outside ? MarkingForm.Problem.SupportOutside : MarkingForm.Problem.SupportTooLong;
        return (answer is null ? unfit : ProblemOf(answer)) switch
        {
            MarkingForm.Problem.None => new Posted(answer?.Result?.Outcome == AnnotationOutcome.Recorded ? MarkingScreen.Outcome.Now : null, null),
            MarkingForm.Problem.Expired => Expired(sources, target, given),
            var problem when desk.Forms.Of(opened.Load, target) is { } served =>
                new Posted(null, new MarkingForm.View(target.Item ?? 0, taxonomy, opening) { Suggestion = served.Suggestion, Read = served.Read, Given = given, Refused = problem }),
            _ => Expired(sources, target, given),
        };
    }

    private static Posted Expired(MarkingSources sources, ServedForm target, MarkingForm.Marked given) =>
        new(null, MarkingFormPage.Open(sources, target) is { } opened ? opened with { Given = given, Refused = MarkingForm.Problem.Expired } : null);

    /// <summary>What the form carries as marked, judged by nothing; the axes are the ones of the taxonomy in force.</summary>
    internal static MarkingForm.Marked GivenOf(IFormCollection form, Taxonomy inForce)
    {
        var axes = inForce.Axes.Select(axis => (axis.Id, Value: form[MarkingForm.AxisFieldOf(axis.Id)].ToString())).Where(axis => axis.Value.Length > 0);
        return new MarkingForm.Marked(Sent(form, MarkingForm.ChoiceField), Sent(form, MarkingForm.PrincipalField).FirstOrDefault(), axes.ToDictionary(axis => axis.Id, axis => axis.Value, StringComparer.Ordinal))
        {
            Undecided = form.ContainsKey(MarkingForm.UndecidedField),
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
        _ => throw new InvalidOperationException($"The recording ended in {answer.Result?.Outcome}, which a form of the screen never asks for."),
    };

    /// <summary>What became of the form posted: recorded now or by an earlier sending, or the form to give back; neither when the item is no longer of the person.</summary>
    internal sealed record Posted(MarkingScreen.Outcome? Recorded, MarkingForm.View? Refused);
}
