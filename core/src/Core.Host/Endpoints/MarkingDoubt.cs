using System.Globalization;
using Core.Annotation;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reading;

namespace Core.Host.Endpoints;

/// <summary>
/// The doubt about a word of the block, raised from the glossary beside the annotation. The page sends only the number of the item and the one of the word: the server opens the item again,
/// cuts its words as it did for the list and keeps the one in that place, if the text is still the one the list was made of.
/// </summary>
internal static class MarkingDoubt
{
    /// <summary>The doubt just raised comes back as a mark in the address, which never says the word.</summary>
    internal const string RaisedMark = "duvida-registrada";

    /// <summary>Whether the post asks for the list of words, to open it or to raise a doubt from it.</summary>
    internal static bool IsAsked(IFormCollection? form) => form?[MaterialText.ActKey].ToString() is DoubtWords.OpenAct or DoubtWords.RaiseAct;

    /// <summary>The address of the glossary of the item after the doubt was raised, which keeps the opening of the form beside it.</summary>
    internal static string RaisedAddressOf(long item, string opening) => $"{CriteriaRegion.Keeping(opening, ScreenPaths.MarkingGlossaryOf(item))}&{RaisedMark}";

    /// <summary>What became of what the post asks; none when the item is not assigned to the person any more.</summary>
    internal static async Task<DoubtWords.Standing?> AnsweredAsync(MarkingSources sources, ServedForm target, ReadItems read, IFormCollection form, CancellationToken cancellationToken)
    {
        if (form[MaterialText.ActKey] != DoubtWords.RaiseAct)
        {
            return DoubtWords.Standing.Asked;
        }

        var sent = form[DoubtWords.WordField].ToString();
        if (sent.Length == 0)
        {
            return DoubtWords.Standing.NothingChosen;
        }

        // An item out of the list kept is of a block opened since, or the list was lost in a restart: the number would say another word.
        if (NumbersOf(sent) is not (var item, var word) || read.Doubtable.GetValueOrDefault(item) is not { } clearance)
        {
            return DoubtWords.Standing.Outdated;
        }

        var opened = await sources.Desk!.OpenAsync(target.Reader, target.Domain, [item], cancellationToken);
        if (opened?.Outcome is not ContentReadOutcome.Read)
        {
            return opened?.Outcome switch
            {
                ContentReadOutcome.NotFound => await NotFoundAsync(sources, target, cancellationToken),
                ContentReadOutcome.WithoutGrant => DoubtWords.Standing.FunctionLost,
                _ => DoubtWords.Standing.NotRaised,
            };
        }

        return TextWords.Of(opened.Items.Single().Text ?? string.Empty).ElementAtOrDefault(word) is { } term
            ? await RaisedAsync(sources, target, new NewGlossaryDoubt(item, clearance, term), cancellationToken)
            : DoubtWords.Standing.Outdated;
    }

    /// <summary>The status of the page that gives the list back.</summary>
    internal static int StatusOf(DoubtWords.Standing standing) => standing switch
    {
        DoubtWords.Standing.Asked => StatusCodes.Status200OK,
        DoubtWords.Standing.FunctionLost => StatusCodes.Status403Forbidden,
        DoubtWords.Standing.NotRaised => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status400BadRequest,
    };

    // Who lost the grant after the gate has no assignment to be found either, and is told why; none when they still annotate and the item is no longer theirs.
    private static async Task<DoubtWords.Standing?> NotFoundAsync(MarkingSources sources, ServedForm target, CancellationToken cancellationToken) =>
        (sources.Codebook is { } desk ? await desk.MayRaiseDoubtAsync(target.Domain, target.Reader, cancellationToken) : null) switch
        {
            true => null,
            false => DoubtWords.Standing.FunctionLost,
            null => DoubtWords.Standing.NotRaised,
        };

    private static async Task<DoubtWords.Standing?> RaisedAsync(MarkingSources sources, ServedForm target, NewGlossaryDoubt doubt, CancellationToken cancellationToken) =>
        (sources.Codebook is { } desk ? await desk.RaiseDoubtAsync(target.Domain, target.Reader, doubt, cancellationToken) : null) switch
        {
            GlossaryDoubtOutcome.Raised => DoubtWords.Standing.Raised,
            GlossaryDoubtOutcome.NotAnnotation => DoubtWords.Standing.FunctionLost,
            GlossaryDoubtOutcome.ItemNotFound => null,
            GlossaryDoubtOutcome.TextChanged => DoubtWords.Standing.Outdated,
            _ => DoubtWords.Standing.NotRaised,
        };

    private static (long Item, int Word)? NumbersOf(string sent) =>
        sent.Split(':') is [var item, var word]
        && long.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out var asked) && int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var place)
            ? (asked, place)
            : null;
}
