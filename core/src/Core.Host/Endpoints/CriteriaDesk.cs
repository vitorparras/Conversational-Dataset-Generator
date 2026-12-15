using Core.Persistence.Content;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// What the screens of the decisions of criterion ask of the server: the decisions of a domain and the recording of one, over the master key read at each access, so that a key that stops
/// being readable stops these screens and no other.
/// </summary>
internal sealed class CriteriaDesk
{
    private readonly IServiceProvider startup;
    private readonly NpgsqlDataSource source;
    private readonly DomainListing domains;

    private CriteriaDesk(IServiceProvider startup, NpgsqlDataSource source, TimeProvider time) =>
        (this.startup, this.source, domains, Time) = (startup, source, new DomainListing(source), time);

    /// <summary>The clock of the host, which says the moment the decisions were read.</summary>
    internal TimeProvider Time { get; }

    /// <summary>The desk of the root; none when no database was declared, and the screens then say it is the host that cannot.</summary>
    /// <param name="provider">The container of the host.</param>
    internal static CriteriaDesk Of(IServiceProvider provider)
    {
        var startup = provider.GetRequiredService<ServiceProvider>();
        return startup.GetService<NpgsqlDataSource>() is { } source ? new CriteriaDesk(startup, source, provider.GetRequiredService<TimeProvider>()) : null!;
    }

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    /// <summary>Every decision of the domain as it stands now, the newest first; none when the key, or one of the decisions, cannot be opened.</summary>
    internal Task<IReadOnlyList<CriterionDecision>?> ReadAsync(long reader, int domainId, CancellationToken cancellationToken) =>
        OverTheKeyAsync<IReadOnlyList<CriterionDecision>>(decisions => decisions.ReadAsync(ContentActor.Person(reader), domainId, at: null, cancellationToken), cancellationToken);

    /// <summary>Records the decision of the person and says what became of it; none when the key cannot be read or the chain is broken, and then nothing was recorded.</summary>
    internal async Task<CriterionOutcome?> RecordAsync(int domainId, long person, CriterionDraft draft, CancellationToken cancellationToken)
    {
        try
        {
            return await OverTheKeyAsync<CriterionOutcome?>(
                async decisions => await decisions.RecordAsync(domainId, person, draft, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        }
        catch (CustodyChainBrokenException)
        {
            return null;
        }
    }

    private async Task<T?> OverTheKeyAsync<T>(Func<CriterionDecisions, Task<T?>> act, CancellationToken cancellationToken)
    {
        if (startup.GetService<IMasterKeySource>() is not { } keys)
        {
            return default;
        }

        using var reading = await keys.ReadAsync(cancellationToken).ConfigureAwait(false);
        return reading.Failure is null
            ? await act(new CriterionDecisions(source, CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false)))).ConfigureAwait(false)
            : default;
    }
}
