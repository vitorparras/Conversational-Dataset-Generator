using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Sealing;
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
    private readonly ItemReadings readings;

    private ItemDesk(IServiceProvider startup, NpgsqlDataSource source)
    {
        this.startup = startup;
        this.source = source;
        listing = new ItemListing(source);
        register = new BatchRegister(source);
        emptied = new EmptiedItemReader(source);
        registry = new PersonRegistry(source);
        domains = new DomainListing(source);
        readings = new ItemReadings(source);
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
        var page = await listing.CountedPageAsync(actor, domainId, new CollectionFilter { Item = itemId, Take = 1 }, 1, _ => 1, cancellationToken).ConfigureAwait(false);
        if (page.Rows is not [var entry])
        {
            return null;
        }

        var origin = await register.ProvenanceAsync(actor, [domainId], itemId, cancellationToken).ConfigureAwait(false);
        var sender = origin is null ? null : (await registry.NamesOfAsync([origin.SubmittedBy], cancellationToken).ConfigureAwait(false)).GetValueOrDefault(origin.SubmittedBy, Removed);
        var record = entry.Condition == CollectionCondition.Emptied ? await emptied.ReadAsync(actor, domainId, itemId, cancellationToken).ConfigureAwait(false) : null;
        var read = await readings.CountAsync(actor, domainId, itemId, cancellationToken).ConfigureAwait(false);
        return new ItemFacts(entry, origin?.SubmittedAt, sender, record, read ?? 0) { WithoutGrant = read is null };
    }

    /// <summary>
    /// The pseudonymized text of the item, read by whoever asks from a page that saw the count of readings given, which is taken again under the lock of the person and the item, so
    /// that an opening sent again reads nothing; none when the key cannot be read, and then nothing was read.
    /// </summary>
    internal Task<ContentReadResult?> TextAsync(long reader, int domainId, long itemId, long seen, CancellationToken cancellationToken) => WithContentAsync(
        async content =>
        {
            var read = await CompositionRoot.MaterialReaderOf(source, content).OpenOnceAsync(ContentActor.Person(reader), domainId, itemId, seen, cancellationToken).ConfigureAwait(false);
            return read.Items is [var item] ? item with { Term = read.Term } : new ContentReadResult { Outcome = read.Outcome, Refusal = read.Refusal };
        },
        unread: (ContentReadResult?)null,
        cancellationToken);

    /// <summary>The decision on the open reports of the item; the text is unavailable when the key cannot be read, and then nothing was decided.</summary>
    internal Task<ItemDecisionOutcome> DecideAsync(ItemReports reports, ItemDecision decision, CancellationToken cancellationToken) =>
        WithContentAsync(content => reports.DecideAsync(CompositionRoot.ReplacementOf(source, content), decision, cancellationToken), ItemDecisionOutcome.TextUnavailable, cancellationToken);

    // What opens and seals the content lives while the key read does, and the work runs within it.
    private async Task<T> WithContentAsync<T>(Func<ProtectedContent, Task<T>> work, T unread, CancellationToken cancellationToken)
    {
        if (startup.GetService<IMasterKeySource>() is not { } keys)
        {
            return unread;
        }

        using var reading = await keys.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            return unread;
        }

        var content = CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false));
        return await work(content).ConfigureAwait(false);
    }

    /// <summary>
    /// The facts of an item: its line of the stock, when its submission came and who sent it, the record of its emptying, when it was emptied, and how many times the person who
    /// asks opened its text.
    /// </summary>
    internal sealed record ItemFacts(CollectionEntry Entry, DateTimeOffset? SubmittedAt, string? SubmittedBy, EmptiedItem? Emptied, long Readings)
    {
        /// <summary>Whether the person lost the grant since the gate, and the readings are then no count of theirs: the opening of the text refuses it.</summary>
        public bool WithoutGrant { get; init; }
    }
}
