using Core.Export;
using Core.Export.Writing;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Content.Reading;

namespace Core.Host.Releasing;

/// <summary>How the gathering of a set ended: with everything the files are written from, or with what stopped it, and with neither when the domain has no such campaign.</summary>
internal sealed record ReleaseGathering
{
    /// <summary>What the files are written from; none when anything stopped it.</summary>
    internal DatasetContent? Content { get; init; }

    /// <summary>What the manifest says was asked, without the words of the seal, which are of a delivery; there whenever the content is.</summary>
    internal DatasetCut? Cut { get; init; }

    /// <summary>What the reversal maps say was in the texts, by the code of each item in the files, for the audit alone; an item whose map does not open is not here.</summary>
    internal IReadOnlyDictionary<string, IReadOnlyCollection<string>> Names { get; init; } = new Dictionary<string, IReadOnlyCollection<string>>();

    /// <summary>What refuses the set now.</summary>
    internal IReadOnlyList<ExportRefusal> Refusals { get; init; } = [];

    /// <summary>What is no longer as asked. No text was read.</summary>
    internal IReadOnlyList<ExportDifference> Differences { get; init; } = [];

    /// <summary>The code of the item whose text could not be read, which stops it all.</summary>
    internal string? Unread { get; init; }

    /// <summary>Why it could not.</summary>
    internal ContentReadOutcome? Reason { get; init; }

    /// <summary>Gathers the set, after holding the selection of the same moment against the one asked for.</summary>
    /// <param name="reader">Reads the campaign.</param>
    /// <param name="ask">What was asked.</param>
    /// <param name="select">The selection of what is recorded.</param>
    /// <param name="translate">What was gathered as the writer takes it.</param>
    /// <param name="cancellationToken">Cancels the gathering.</param>
    internal static async Task<ReleaseGathering> OfAsync(
        ExportContentReader reader, ReleaseAsk ask, Func<ExportFacts, ExportSelection> select, Func<GatheredContent, ExportSelection, DatasetContent> translate, CancellationToken cancellationToken)
    {
        var stopped = new ReleaseGathering();
        ExportSelection? found = null;
        var gathered = await reader.GatherAsync(ask.Domain, ask.Campaign, Choose, cancellationToken).ConfigureAwait(false);
        return gathered switch
        {
            { Content: { } content } => new ReleaseGathering { Content = translate(content, found!), Names = content.Names },
            { Unread: { } code } => new ReleaseGathering { Unread = code, Reason = gathered.Reason },
            _ => stopped,
        };

        ExportChoice? Choose(ExportFacts facts)
        {
            found = select(facts);
            stopped = found.Refusals.Count > 0 ? new ReleaseGathering { Refusals = found.Refusals } : new ReleaseGathering { Differences = ExportComparison.Of(ask.Asked, found) };
            return stopped is { Refusals.Count: 0, Differences.Count: 0 } ? new ExportChoice(found.Items, found.Undecidable) { KeepsTextsClosed = ask.KeepsTextsClosed, OpensNamesOf = ask.OpensNamesOf } : null;
        }
    }
}
