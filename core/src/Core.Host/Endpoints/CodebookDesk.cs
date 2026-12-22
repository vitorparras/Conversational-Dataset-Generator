using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// What the screens ask of the server about what the curation writes beside the taxonomy of a domain: the decisions of criterion, the glossary, and the recording of one of either, over the
/// master key read at each access, so that a key that stops being readable stops these screens and no other.
/// </summary>
internal sealed class CodebookDesk
{
    private readonly IServiceProvider startup;
    private readonly NpgsqlDataSource source;
    private readonly DomainListing domains;

    private CodebookDesk(IServiceProvider startup, NpgsqlDataSource source, TimeProvider time) =>
        (this.startup, this.source, domains, Time) = (startup, source, new DomainListing(source), time);

    /// <summary>The clock of the host, which says the moment they were read.</summary>
    internal TimeProvider Time { get; }

    /// <summary>The desk of the root; none when no database was declared, and the screens then say it is the host that cannot.</summary>
    /// <param name="provider">The container of the host.</param>
    internal static CodebookDesk Of(IServiceProvider provider)
    {
        var startup = provider.GetService<ServiceProvider>();
        return startup?.GetService<NpgsqlDataSource>() is { } source ? new CodebookDesk(startup, source, provider.GetRequiredService<TimeProvider>()) : null!;
    }

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    /// <summary>
    /// The taxonomy as it may be shown now, without the examples of the categories that had one found in material that came in later, and which those are. It asks for no key, and
    /// is read at each screen, since material comes in while the host serves.
    /// </summary>
    internal async Task<(Taxonomy Shown, IReadOnlyList<string> Withheld)> ShownAsync(int domainId, Taxonomy inForce, CancellationToken cancellationToken)
    {
        var withheld = await new TaxonomyVersions(source).WithheldAsync(ContentActor.Of(SystemWork.Taxonomy), domainId, inForce.Version, cancellationToken).ConfigureAwait(false);
        return (inForce with { Categories = [.. inForce.Categories.Select(one => withheld.Contains(one.Id) ? one with { Includes = [], Excludes = [] } : one)] }, withheld);
    }

    /// <summary>Every decision of the domain as it stands now, the newest first; none when the key, or one of the decisions, cannot be opened.</summary>
    internal Task<IReadOnlyList<CriterionDecision>?> ReadCriteriaAsync(long reader, int domainId, CancellationToken cancellationToken) =>
        OverTheKeyAsync<IReadOnlyList<CriterionDecision>>(content => CompositionRoot.CriteriaOf(source, content).ReadAsync(ContentActor.Person(reader), domainId, at: null, cancellationToken), cancellationToken);

    /// <summary>Every entry of the glossary of the domain, the newest first; none when the key, or one of the entries, cannot be opened.</summary>
    internal Task<IReadOnlyList<GlossaryEntry>?> ReadGlossaryAsync(long reader, int domainId, CancellationToken cancellationToken) =>
        OverTheKeyAsync<IReadOnlyList<GlossaryEntry>>(content => CompositionRoot.GlossaryOf(source, content).ReadAsync(ContentActor.Person(reader), domainId, cancellationToken), cancellationToken);

    /// <summary>Every doubt of the domain no entry answered, the newest first; none when the key, or one of the doubts, cannot be opened.</summary>
    internal Task<IReadOnlyList<GlossaryDoubt>?> ReadDoubtsAsync(long reader, int domainId, CancellationToken cancellationToken) =>
        OverTheKeyAsync(content => CompositionRoot.DoubtsOf(source, content, Time).ReadOpenAsync(ContentActor.Person(reader), domainId, cancellationToken), cancellationToken);

    /// <summary>Records the decision of the person and says what became of it; none when the key cannot be read or the chain is broken, and then nothing was recorded.</summary>
    internal Task<CriterionOutcome?> RecordAsync(int domainId, long author, CriterionDraft draft, CancellationToken cancellationToken) => OverTheChainAsync<CriterionOutcome?>(
        async content => await CompositionRoot.CriteriaOf(source, content).RecordAsync(domainId, author, draft, cancellationToken).ConfigureAwait(false), cancellationToken);

    /// <summary>Records the entry of the person and says what became of it; none when the key cannot be read or the chain is broken, and then nothing was recorded.</summary>
    internal Task<GlossaryRecording?> RecordAsync(int domainId, long author, GlossaryDraft draft, CancellationToken cancellationToken) => OverTheChainAsync<GlossaryRecording?>(
        async content => await CompositionRoot.GlossaryOf(source, content).RecordAsync(domainId, author, draft, cancellationToken).ConfigureAwait(false), cancellationToken);

    /// <summary>Whether the person annotates in the domain now, and so may raise a doubt there; none when the key cannot be read.</summary>
    internal Task<bool?> MayRaiseDoubtAsync(int domainId, long author, CancellationToken cancellationToken) => OverTheKeyAsync<bool?>(
        async content => await CompositionRoot.DoubtsOf(source, content, Time).MayRaiseAsync(domainId, author, cancellationToken).ConfigureAwait(false), cancellationToken);

    /// <summary>Raises the doubt of the person and says what became of it; none when the key cannot be read or the chain is broken, and then nothing was raised.</summary>
    internal Task<GlossaryDoubtOutcome?> RaiseDoubtAsync(int domainId, long author, NewGlossaryDoubt doubt, CancellationToken cancellationToken) => OverTheChainAsync<GlossaryDoubtOutcome?>(
        async content => await CompositionRoot.DoubtsOf(source, content, Time).RaiseAsync(domainId, author, doubt, cancellationToken).ConfigureAwait(false), cancellationToken);

    private async Task<T?> OverTheChainAsync<T>(Func<ProtectedContent, Task<T?>> record, CancellationToken cancellationToken)
    {
        try
        {
            return await OverTheKeyAsync(record, cancellationToken).ConfigureAwait(false);
        }
        catch (CustodyChainBrokenException)
        {
            return default;
        }
    }

    private async Task<T?> OverTheKeyAsync<T>(Func<ProtectedContent, Task<T?>> act, CancellationToken cancellationToken)
    {
        if (startup.GetService<IMasterKeySource>() is not { } keys)
        {
            return default;
        }

        using var reading = await keys.ReadAsync(cancellationToken).ConfigureAwait(false);
        return reading.Failure is null
            ? await act(CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false))).ConfigureAwait(false)
            : default;
    }
}
