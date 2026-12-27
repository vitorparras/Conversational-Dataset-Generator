using Core.Export;
using Core.Export.Writing;
using Core.Persistence.Content.Exporting;
using Npgsql;

namespace Core.Host.Releasing;

/// <summary>Says what would leave of a campaign, or everything that stops it, by what the configuration declares, and gathers it once it is asked for.</summary>
internal sealed class ReleaseSelections
{
    private readonly NpgsqlDataSource source;
    private readonly DomainShifts shifts;
    private readonly ReleaseTerms terms;

    /// <summary>Keeps what the selection is made with.</summary>
    /// <param name="source">The source with the credential of the application.</param>
    /// <param name="shifts">How the shift of the dates of a domain stands.</param>
    /// <param name="terms">What the installation declares.</param>
    internal ReleaseSelections(NpgsqlDataSource source, DomainShifts shifts, ReleaseTerms terms)
    {
        this.source = source;
        this.shifts = shifts;
        this.terms = terms;
    }

    /// <summary>The selection; null when the domain has no campaign with that number. Who asks has to be judged before.</summary>
    internal async Task<ExportSelection?> OfAsync(int domainId, long campaign, ExportRequest request, CancellationToken cancellationToken) =>
        await ExportReading.ReadAsync(source, domainId, campaign, cancellationToken).ConfigureAwait(false) is { } facts
            ? SelectionOf(facts, await shifts.OfAsync(domainId, cancellationToken).ConfigureAwait(false), request)
            : null;

    /// <summary>Everything the files are written from, if what is recorded now is still what was asked for. Who asks has to be judged before.</summary>
    internal Task<ReleaseGathering> GatherAsync(ReleaseAsk ask, CancellationToken cancellationToken) => shifts.WithAsync(
        ask.Domain,
        async (shift, days, content) => content is not null && days is { } moved
            ? await ReleaseGathering.OfAsync(
                CompositionRoot.ReleaseReaderOf(source, content),
                ask,
                facts => SelectionOf(facts, shift, ask.Request),
                (gathered, selection) => ReleaseContent.Of(gathered, selection, moved, terms.LegalBasis),
                cancellationToken).ConfigureAwait(false)
            : await RefusedAsync(ask, shift, cancellationToken).ConfigureAwait(false),
        cancellationToken);

    /// <summary>What the manifest says was asked, and of what wrote it.</summary>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="request">What was asked.</param>
    /// <param name="sealWords">What the seal of the chain protects, without a moment.</param>
    internal DatasetCut CutOf(string domain, ExportRequest request, string sealWords) => new()
    {
        CoreVersion = terms.CoreVersion,
        SanitizationVersion = CompositionRoot.StepsOf().Version,
        Request = request,
        Conditions = terms.Conditions,
        Floors = terms.Floors(domain),
        SealWords = sealWords,
    };

    private async Task<ReleaseGathering> RefusedAsync(ReleaseAsk ask, ShiftStanding shift, CancellationToken cancellationToken) =>
        await ExportReading.ReadAsync(source, ask.Domain, ask.Campaign, cancellationToken).ConfigureAwait(false) is { } facts
            ? new ReleaseGathering { Refusals = SelectionOf(facts, shift, ask.Request).Refusals }
            : new ReleaseGathering();

    private ExportSelection SelectionOf(ExportFacts facts, ShiftStanding shift, ExportRequest request) => ExportRule.Of(
        ReleaseStanding.Of(facts, shift, CompositionRoot.StepsOf().Order.Select(step => step.Name)), request, terms.Conditions, terms.Floors(facts.Domain));
}
