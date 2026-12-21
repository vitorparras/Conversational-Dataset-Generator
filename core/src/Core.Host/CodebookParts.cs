using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Domains;
using Npgsql;

namespace Core.Host;

/// <summary>
/// Joins, for the start, the domains of the database, the reading of their files by the annotation and the writing of the versions loaded: the host composes and decides nothing.
/// </summary>
internal static class CodebookParts
{
    /// <summary>The domains of the database, as the check of the start reads them.</summary>
    internal static Func<CancellationToken, Task<IReadOnlyList<TaxonomyDomain>>> DomainsOf(NpgsqlDataSource source) =>
        async token => [.. (await new DomainListing(source).ListAsync(token).ConfigureAwait(false)).Select(domain => new TaxonomyDomain(domain.Id, domain.Name))];

    /// <summary>
    /// The writing of the versions the check of the start loaded, each once, after each new one is compared with the last of its domain; a change not declared and a database that fails
    /// refuse the start, as any other refusal of the writing.
    /// </summary>
    internal static Func<IReadOnlyList<TaxonomyInForce>, CancellationToken, Task<string?>> RecorderOf(NpgsqlDataSource source) =>
        async (loaded, token) =>
        {
            try
            {
                var versions = new TaxonomyVersions(source);
                var defects = new List<string>();
                foreach (var one in loaded)
                {
                    if (await versions.PreviousAsync(one.Domain.Id, one.Taxonomy.Version, token).ConfigureAwait(false) is { } previous)
                    {
                        defects.AddRange(TaxonomyComparison.DefectsOf(one.Taxonomy, [new RecordedCategories(previous.Version, previous.CategoryDigests)], previous.Annotated)
                            .Select(defect => $"domínio '{one.Domain.Name}', arquivo '{one.File}': {defect}"));
                    }
                }

                return defects.Count > 0 ? string.Join("; ", defects) : await versions.RecordAsync([.. loaded.Select(RowOf)], token).ConfigureAwait(false);
            }
            catch (NpgsqlException failed)
            {
                return $"o banco não gravou as versões da taxonomia{(failed.SqlState is { } state ? $" (SQLSTATE {state})" : null)}; confira o banco e inicie de novo";
            }
        };

    /// <summary>The domains as the list shows them, each with the version it works under; the dimensions are declared in the same file, so they share its version.</summary>
    internal static IReadOnlyList<ListedDomain> Versioned(IEnumerable<ListedDomain> listed, TaxonomiesInForce? kept) =>
        [.. listed.Select(domain => kept?.Of(domain.Id) is { } loaded ? domain with { TaxonomyVersion = loaded.Taxonomy.Version, DimensionsVersion = loaded.Taxonomy.Version } : domain)];

    /// <summary>The row the start writes of what it loaded: each category as its id or parent/id, each value as axis/value, one per line, no values with no axis and no changes with none declared.</summary>
    internal static TaxonomyVersionRow RowOf(TaxonomyInForce loaded) =>
        new(
            loaded.Domain.Id,
            loaded.Domain.Name,
            loaded.Taxonomy.Version,
            loaded.Digest,
            string.Join('\n', loaded.Taxonomy.Categories.Select(one => one.Parent is { } parent ? parent + "/" + one.Id : one.Id)),
            loaded.Taxonomy.Axes.Count == 0 ? null : string.Join('\n', loaded.Taxonomy.Axes.SelectMany(axis => axis.Values.Select(value => axis.Id + "/" + value.Id))),
            string.Join('\n', loaded.Taxonomy.UndecidedReasons.Select(reason => reason.Id)),
            TaxonomyComparison.DigestsOf(loaded.Taxonomy),
            loaded.Taxonomy.Changes is { Count: > 0 } changes ? string.Join('\n', changes.Select(change => NameOf(change.Kind) + "/" + change.Category)) : null);

    /// <summary>The kind of a change as the database and the chain name it.</summary>
    private static string NameOf(TaxonomyChangeKind kind) => kind switch
    {
        TaxonomyChangeKind.Clarified => "clarified",
        TaxonomyChangeKind.Redefined => "redefined",
        TaxonomyChangeKind.Removed => "removed",
        TaxonomyChangeKind.Split => "split",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of the change has no name in the database."),
    };
}
