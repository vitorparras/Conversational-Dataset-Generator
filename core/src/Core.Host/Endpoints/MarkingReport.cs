using Core.Annotation;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reporting;

namespace Core.Host.Endpoints;

/// <summary>
/// The report of personal data made from the screen of annotation: the sentences of every item of the block, whoever annotates it, cut as the support is, and the sending of the ones marked. The page
/// sends only the names of the pieces and a motive of the list, and the limits are always the ones of the cut kept under the opening of the form.
/// </summary>
internal static class MarkingReport
{
    /// <summary>The report just sent comes back as a mark in the address, as the annotation recorded does.</summary>
    internal const string SentMark = "relatado";

    /// <summary>Whether the post asks for the report in the place of the text, to open it or to send it.</summary>
    internal static bool IsAsked(IFormCollection? form) => form?[MaterialText.ActKey].ToString() is ReportRegion.OpenAct or ReportRegion.SendAct;

    /// <summary>The address of the item after the report was sent, which keeps the opening of the form beside it.</summary>
    internal static string SentAddressOf(long item, string opening) => $"{CriteriaRegion.Keeping(opening, ScreenPaths.MarkingItemOf(item))}&{SentMark}";

    /// <summary>What the post asks of the report: nothing yet when it only opens it, and what became of it when it sends it; none when the person has no item of its material any more.</summary>
    internal static async Task<ReportRegion.Given?> AnsweredAsync(MarkingSources sources, ServedForm target, ReadItems read, IFormCollection form, CancellationToken cancellationToken)
    {
        if (form[MaterialText.ActKey] != ReportRegion.SendAct)
        {
            return new ReportRegion.Given([], null, ReportRegion.Standing.Asked);
        }

        var names = form[ReportRegion.PieceField].OfType<string>().ToHashSet(StringComparer.Ordinal);
        var given = new ReportRegion.Given(names, form[ReportRegion.MotiveField], ReportRegion.Standing.NothingMarked);
        if (names.Count == 0)
        {
            return given;
        }

        // A name outside the cut kept is of a block opened since, or the cut was lost in a restart: the marks would say other words, so none is given back.
        var marked = read.Reportable.Where(piece => names.Contains(SupportList.NameOf(piece))).ToList();
        if (marked.Count != names.Count)
        {
            return given with { Marked = [], Standing = ReportRegion.Standing.Outdated };
        }

        if (ReportMotives.Parse(given.Motive) is not { } motive)
        {
            return given with { Standing = ReportRegion.Standing.MotiveMissing };
        }

        var outcome = sources.Reports is { } reports
            ? await reports.RecordAsync(new ReportRequest(target.Reader, target.Domain, marked, motive), cancellationToken)
            : ReportOutcome.NotRecorded;
        return outcome switch
        {
            ReportOutcome.Recorded => given with { Standing = ReportRegion.Standing.Sent },
            ReportOutcome.WithoutGrant => given with { Standing = ReportRegion.Standing.WithoutGrant },
            ReportOutcome.ItemNotFound => null,
            ReportOutcome.TextChanged => given with { Marked = [], Standing = ReportRegion.Standing.Outdated },
            ReportOutcome.NotRecorded => given with { Standing = ReportRegion.Standing.NotRecorded },
            _ => throw new ArgumentOutOfRangeException(nameof(form), outcome, "The report ended in a way the screen does not answer."),
        };
    }

    /// <summary>The sentences of each item offered, in the order of the block; the whole text only where it is a single sentence, since the sentences already cover it.</summary>
    internal static IReadOnlyList<AnnotationSupport> CutOf(IReadOnlyDictionary<long, long?> offered, IReadOnlyDictionary<long, ContentReadResult> opened) =>
        [.. offered.Select(item => MarkingSupport.CutOf(item.Key, item.Value, opened.GetValueOrDefault(item.Key)))
            .SelectMany(cut => cut.Where(piece => piece.Unit != SupportUnit.Whole || cut.Count == 1))];

    /// <summary>The status of the page that gives the report back.</summary>
    internal static int StatusOf(ReportRegion.Standing standing) => standing switch
    {
        ReportRegion.Standing.Asked => StatusCodes.Status200OK,
        ReportRegion.Standing.NotRecorded => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status400BadRequest,
    };
}
