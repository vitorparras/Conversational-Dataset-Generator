using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Core.Platform.Startup;
using Npgsql;

namespace Core.Host;

/// <summary>
/// Joins, for the start, the domains of the database, the reading of their files by the annotation and the writing of the versions loaded: the host composes and decides nothing.
/// </summary>
internal static class CodebookParts
{
    /// <summary>The check of the start over the folder declared, which keeps what it loaded where the host's container finds it.</summary>
    internal static IStartupCheck CheckOf(IServiceProvider provider, string folder)
    {
        var source = provider.GetRequiredService<NpgsqlDataSource>();
        return new TaxonomyCheck(
            async token => [.. (await new DomainListing(source).ListAsync(token).ConfigureAwait(false)).Select(domain => new TaxonomyDomain(domain.Id, domain.Name))],
            folder,
            (loaded, token) => new TaxonomyVersions(source).RecordAsync([.. loaded.Select(RowOf)], token),
            provider.GetRequiredService<TaxonomiesInForce>());
    }

    /// <summary>The domains as the list shows them, each with the version it works under; the dimensions are declared in the same file, so they share its version.</summary>
    internal static IReadOnlyList<ListedDomain> Versioned(IEnumerable<ListedDomain> listed, TaxonomiesInForce? kept) =>
        [.. listed.Select(domain => kept?.Of(domain.Id) is { } loaded ? domain with { TaxonomyVersion = loaded.Taxonomy.Version, DimensionsVersion = loaded.Taxonomy.Version } : domain)];

    /// <summary>The row the start writes of what it loaded: each category as its id or parent/id, each value as axis/value, one per line, and no values with no axis.</summary>
    internal static TaxonomyVersionRow RowOf(TaxonomyInForce loaded) =>
        new(
            loaded.Domain.Id,
            loaded.Taxonomy.Version,
            loaded.Digest,
            string.Join('\n', loaded.Taxonomy.Categories.Select(one => one.Parent is { } parent ? parent + "/" + one.Id : one.Id)),
            loaded.Taxonomy.Axes.Count == 0 ? null : string.Join('\n', loaded.Taxonomy.Axes.SelectMany(axis => axis.Values.Select(value => axis.Id + "/" + value))),
            string.Join('\n', loaded.Taxonomy.UndecidedReasons));
}
