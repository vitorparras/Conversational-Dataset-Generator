using Core.Export;
using Core.Export.Writing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content.Exporting;
using Npgsql;

namespace Core.Host.Releasing;

/// <summary>Says what would leave of a campaign, or everything that stops it, by what the configuration declares, and gathers it once it is asked for.</summary>
internal sealed class ReleaseSelections
{
    private readonly NpgsqlDataSource source;
    private readonly DomainShifts shifts;
    private readonly ReleaseTerms terms;
    private readonly SanitizationSteps steps;

    /// <summary>Keeps what the selection is made with.</summary>
    /// <param name="source">The source with the credential of the application.</param>
    /// <param name="shifts">How the shift of the dates of a domain stands.</param>
    /// <param name="terms">What the installation declares.</param>
    /// <param name="steps">The steps of the sanitization, each of which needs a case in the synthetic set.</param>
    /// <exception cref="ArgumentException">There is no step, which would leave nothing to hold the synthetic set against.</exception>
    internal ReleaseSelections(NpgsqlDataSource source, DomainShifts shifts, ReleaseTerms terms, SanitizationSteps steps)
    {
        if (steps.Order.Count == 0)
        {
            throw new ArgumentException("There is no step of the sanitization.", nameof(steps));
        }

        this.source = source;
        this.shifts = shifts;
        this.terms = terms;
        this.steps = steps;
    }

    /// <summary>Whether the installation knows the condition.</summary>
    internal bool Knows(string condition) => terms.Conditions.Contains(condition, StringComparer.Ordinal);

    /// <summary>What a production is made by, as the database keeps it, which takes no version that was not obtained but by a plain word.</summary>
    internal ExportRunVersions Versions => new(terms.CoreVersion.Trim('<', '>'), steps.Version);

    /// <summary>What the request would take now, selected again as it was asked; none when its condition is not declared anymore or its campaign is not there.</summary>
    internal async Task<ReleaseView?> OfAsync(int domainId, AskedExport asked, CancellationToken cancellationToken) =>
        Knows(asked.Condition) && await ExportListing.ClosedAsync(source, domainId, asked.Campaign, cancellationToken).ConfigureAwait(false) is { } campaign
            ? await OfAsync(domainId, campaign, new ExportRequest(asked.Condition, asked.LeavesOut), cancellationToken).ConfigureAwait(false)
            : null;

    /// <summary>What would leave of the campaign as it is asked, or under the strictest condition, which covers everything, when nothing was asked yet. Who asks has to be judged before.</summary>
    internal async Task<ReleaseView?> OfAsync(int domainId, ClosedCampaign campaign, ExportRequest? request, CancellationToken cancellationToken)
    {
        if (await ExportReading.ReadAsync(source, domainId, campaign.Id, cancellationToken).ConfigureAwait(false) is not { } facts)
        {
            return null;
        }

        var shift = await shifts.OfAsync(domainId, cancellationToken).ConfigureAwait(false);
        return new ReleaseView(campaign, SelectionOf(facts, shift, request ?? new ExportRequest(terms.Conditions[0], LeavesOut: false)), terms.Floors(facts.Domain))
        {
            Conditions = terms.Conditions,
            OpinionAt = facts.Opinion?.IssuedAt
        };
    }

    /// <summary>Everything the files are written from, if what is recorded now is still what was asked for. Who asks has to be judged before.</summary>
    internal async Task<ReleaseGathering> GatherAsync(ReleaseAsk ask, CancellationToken cancellationToken)
    {
        var made = await shifts.WithAsync(
            ask.Domain,
            async (shift, days, content) => content is not null && days is { } moved
                ? await ReleaseGathering.OfAsync(
                    CompositionRoot.ReleaseReaderOf(source, content),
                    ask,
                    facts => SelectionOf(facts, shift, ask.Request),
                    (gathered, selection) => ReleaseContent.Of(gathered, selection, moved, terms.LegalBasis),
                    cancellationToken).ConfigureAwait(false)
                : await RefusedAsync(ask, shift, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return made.Content is { } written ? made with { Cut = CutOf(written.Domain, ask.Request) } : made;
    }

    /// <summary>The digest of what would leave by what is recorded, under a shift already read; none when something stops it.</summary>
    internal string? DigestOf(ExportFacts facts, ExportRequest request) => SetOf(facts, request)?.Digest;

    /// <summary>The same, with the condition the set leaves under.</summary>
    internal ExportDeliverySet? SetOf(ExportFacts facts, ExportRequest request) =>
        SelectionOf(facts, ShiftStanding.Kept, request) is { Refusals.Count: 0, Digest: { } digest, Condition: { } condition } ? new ExportDeliverySet(digest, condition) : null;

    /// <summary>What the manifest says was asked, and of what wrote it.</summary>
    /// <param name="domain">The name of the domain.</param>
    /// <param name="request">What was asked.</param>
    internal DatasetCut CutOf(string domain, ExportRequest request) => new()
    {
        CoreVersion = terms.CoreVersion,
        SanitizationVersion = steps.Version,
        Request = request,
        Conditions = terms.Conditions,
        Floors = terms.Floors(domain),
        SealWords = terms.SealWords,
    };

    private async Task<ReleaseGathering> RefusedAsync(ReleaseAsk ask, ShiftStanding shift, CancellationToken cancellationToken) =>
        await ExportReading.ReadAsync(source, ask.Domain, ask.Campaign, cancellationToken).ConfigureAwait(false) is { } facts
            ? new ReleaseGathering { Refusals = SelectionOf(facts, shift, ask.Request).Refusals }
            : new ReleaseGathering();

    private ExportSelection SelectionOf(ExportFacts facts, ShiftStanding shift, ExportRequest request) => ExportRule.Of(
        ReleaseStanding.Of(facts, shift, steps.Order.Select(step => step.Name)), request, terms.Conditions, terms.Floors(facts.Domain));
}
