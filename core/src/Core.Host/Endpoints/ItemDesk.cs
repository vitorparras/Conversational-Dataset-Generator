using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody;
using Core.Persistence.Domains;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Host.Endpoints;

/// <summary>
/// What the screen of an item of the stock reads: its facts, from the listing, the batch and the record of the emptying, none of which is a text; and, when asked, its pseudonymized
/// text, opened by the reader of the content under the grant of the person who asks, which the chain records before the text is opened.
/// </summary>
internal sealed class ItemDesk
{
    private const string Removed = "Pessoa removida";

    private readonly IServiceProvider startup;
    private readonly NpgsqlDataSource source;
    private readonly ItemListing listing;
    private readonly BatchRegister register;
    private readonly EmptiedItemReader emptied;
    private readonly PersonRegistry registry;
    private readonly DomainListing domains;
    private readonly DomainGrantRegistry grants;

    private ItemDesk(IServiceProvider startup, NpgsqlDataSource source)
    {
        this.startup = startup;
        this.source = source;
        listing = new ItemListing(source);
        register = new BatchRegister(source);
        emptied = new EmptiedItemReader(source);
        registry = new PersonRegistry(source);
        domains = new DomainListing(source);
        grants = new DomainGrantRegistry(source);
    }

    internal static ItemDesk Of(IServiceProvider provider)
    {
        var startup = provider.GetRequiredService<ServiceProvider>();
        return startup.GetService<NpgsqlDataSource>() is { } source ? new ItemDesk(startup, source) : null!;
    }

    /// <summary>The identifier of the domain with the name given, as the active domain of the person names it; none when no domain has the name.</summary>
    internal Task<int?> DomainIdOfAsync(string name, CancellationToken cancellationToken) => GrantedDomains.IdOfAsync(domains, name, cancellationToken);

    /// <summary>The facts of an item of an accepted batch of the domain; none when the domain holds no such item.</summary>
    internal async Task<ItemFacts?> FactsAsync(long reader, int domainId, long itemId, CancellationToken cancellationToken)
    {
        var actor = ContentActor.Person(reader);
        var rows = await listing.PageAsync(actor, domainId, new CollectionFilter { Item = itemId, Take = 1 }, cancellationToken).ConfigureAwait(false);
        if (rows is not [var entry])
        {
            return null;
        }

        var origin = await register.ProvenanceAsync(actor, [domainId], itemId, cancellationToken).ConfigureAwait(false);
        var sender = origin is null ? null : (await registry.NamesOfAsync([origin.SubmittedBy], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(origin.SubmittedBy, Removed);
        var record = entry.Condition == CollectionCondition.Emptied ? await emptied.ReadAsync(actor, domainId, itemId, cancellationToken).ConfigureAwait(false) : null;
        return new ItemFacts(entry, origin?.SubmittedAt, sender, record);
    }

    /// <summary>The pseudonymized text of the item, read by whoever asks; none when the key cannot be read, and then nothing was read.</summary>
    internal async Task<ContentReadResult?> TextAsync(long reader, int domainId, long itemId, CancellationToken cancellationToken)
    {
        if (startup.GetService<IMasterKeySource>() is not { } keys)
        {
            return null;
        }

        using var reading = await keys.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            return null;
        }

        var content = CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false));
        return await CompositionRoot.ReadingOf(source, content)
            .ReadAsync(new ContentRead(ContentActor.Person(reader), ContentColumns.PseudonymizedText, domainId, itemId), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The reference of the term of the grant in force of the person in the domain named, which the text read names; none for a grant written before grants declared one.</summary>
    internal async Task<string?> TermAsync(long reader, string domain, CancellationToken cancellationToken) =>
        (await grants.OfPersonAsync(reader, cancellationToken).ConfigureAwait(false)).FirstOrDefault(grant => grant.Domain == domain && grant is { Expired: false, RevokedAt: null })?.TermReference;

    /// <summary>The facts of an item: its line of the stock, when its submission came and who sent it, and the record of its emptying, when it was emptied.</summary>
    internal sealed record ItemFacts(CollectionEntry Entry, DateTimeOffset? SubmittedAt, string? SubmittedBy, EmptiedItem? Emptied);
}
