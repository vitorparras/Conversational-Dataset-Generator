using Core.Annotation;
using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Domains;
using Core.Platform.Keys;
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
    /// The writing of the versions the check of the start loaded, each once, after each new one is compared with the ones of its domain; the examples of a new one, and of one that comes back into use, are looked for in the material, and what came back goes to the chain; a change
    /// not declared, an example that occurs in the material and a database that fails refuse the start, as any other refusal of the writing.
    /// </summary>
    internal static Func<IReadOnlyList<TaxonomyInForce>, CancellationToken, Task<string?>> RecorderOf(NpgsqlDataSource source, IMasterKeySource keys) =>
        async (loaded, token) =>
        {
            try
            {
                var (sought, back) = await SoughtAsync(source, loaded, token).ConfigureAwait(false);
                return await InTheMaterialAsync(source, keys, sought, token).ConfigureAwait(false)
                    ?? await new TaxonomyVersions(source).RecordAsync(
                        [.. loaded.Select(RowOf)], (row, recorded) => DefectsOf(loaded.Single(one => one.Domain.Id == row.DomainId), recorded), token).ConfigureAwait(false)
                    ?? await BackInUseAsync(source, back, token).ConfigureAwait(false);
            }
            catch (NpgsqlException failed)
            {
                return $"o banco não gravou as versões da taxonomia{(failed.SqlState is { } state ? $" (SQLSTATE {state})" : null)}; confira o banco e inicie de novo";
            }
        };

    /// <summary>Every example of the taxonomy, of what each category includes and of what it does not, as they are looked for in the material.</summary>
    internal static TaxonomyExamples ExamplesOf(Taxonomy inForce) =>
        new(inForce.Version, [.. inForce.Categories.SelectMany(category => category.Includes.Concat(category.Excludes).Select(text => new CategoryExample(category.Id, text)))]);

    /// <summary>What looks for the examples of a domain in the texts that came in, the ones of the glossary and of its taxonomy in force, and withholds the ones found.</summary>
    internal static Func<int, IReadOnlyList<string>, CancellationToken, Task> WithholdingOf(NpgsqlDataSource source, ProtectedContent content, TaxonomiesInForce kept) =>
        (domain, texts, token) => CompositionRoot.ExampleWithholdingOf(source, content).WithholdAsync(domain, kept.Of(domain) is { } loaded ? ExamplesOf(loaded.Taxonomy) : null, texts, token);

    // The versions whose examples are looked for: the ones not recorded yet, and the ones that come back into use with material that came in under another version. The version in use pays nothing, since the
    // material that comes in under it is looked in as it comes. A category withheld already is on no screen, and would refuse every start from then on.
    private static async Task<(List<(TaxonomyInForce Loaded, IReadOnlyList<CategoryExample> Examples)> Sought, List<(TaxonomyInForce Loaded, VersionBackInUse Version)> Back)> SoughtAsync(
        NpgsqlDataSource source, IReadOnlyList<TaxonomyInForce> loaded, CancellationToken cancellationToken)
    {
        var versions = new TaxonomyVersions(source);
        var system = ContentActor.Of(SystemWork.Taxonomy);
        var sought = new List<(TaxonomyInForce Loaded, IReadOnlyList<CategoryExample> Examples)>();
        var back = new List<(TaxonomyInForce Loaded, VersionBackInUse Version)>();
        foreach (var one in loaded)
        {
            var examples = ExamplesOf(one.Taxonomy).Examples;
            if (await versions.LoadedAtAsync(system, one.Domain.Id, one.Taxonomy.Version, cancellationToken).ConfigureAwait(false) is null)
            {
                sought.Add((one, examples));
            }
            else if (await ExampleCheck.BackInUseAsync(source, one.Domain.Id, one.Taxonomy.Version, cancellationToken).ConfigureAwait(false) is { } again)
            {
                back.Add((one, again));
                if (again.MaterialCameIn)
                {
                    var withheld = await versions.WithheldAsync(system, one.Domain.Id, one.Taxonomy.Version, cancellationToken).ConfigureAwait(false);
                    sought.Add((one, [.. examples.Where(example => !withheld.Contains(example.Category, StringComparer.Ordinal))]));
                }
            }
        }

        return (sought, back);
    }

    // Written after the versions, since a start refused leaves the version as it was. Without it, the next version to come back would not know that material came in under this one.
    private static async Task<string?> BackInUseAsync(NpgsqlDataSource source, List<(TaxonomyInForce Loaded, VersionBackInUse Version)> back, CancellationToken cancellationToken)
    {
        foreach (var (one, version) in back)
        {
            if (!await ExampleCheck.RecordBackInUseAsync(source, one.Domain.Id, version, cancellationToken).ConfigureAwait(false))
            {
                return $"domínio '{one.Domain.Name}', arquivo '{one.File}': a cadeia de custódia não registrou que a versão '{one.Taxonomy.Version}' voltou a valer; verifique a cadeia e inicie de novo";
            }
        }

        return null;
    }

    // The refusal names the category, and never the item.
    private static async Task<string?> InTheMaterialAsync(
        NpgsqlDataSource source, IMasterKeySource keys, List<(TaxonomyInForce Loaded, IReadOnlyList<CategoryExample> Examples)> sought, CancellationToken cancellationToken)
    {
        if (sought.Count == 0)
        {
            return null;
        }

        using var reading = await keys.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (reading.Failure is not null)
        {
            return "a chave mestra não pôde ser lida, e os exemplos da taxonomia não foram procurados no material; confira a chave e inicie de novo";
        }

        var check = CompositionRoot.ExampleCheckOf(source, CompositionRoot.ContentOf(reading, await RegisteredLabels.ReadAsync(source, cancellationToken).ConfigureAwait(false)));
        var defects = new List<string>();
        foreach (var (one, examples) in sought)
        {
            var place = $"domínio '{one.Domain.Name}', arquivo '{one.File}': ";
            var (categories, unopened) = await check.CategoriesInTheMaterialAsync(one.Domain.Id, examples, cancellationToken).ConfigureAwait(false);
            defects.AddRange(categories.Select(category => $"{place}a categoria '{category}' tem um exemplo que aparece no material; escreva outro no arquivo"));
            if (unopened > 0)
            {
                var said = unopened == 1
                    ? "1 item do material não abriu, e os exemplos não foram procurados nele por inteiro"
                    : $"{unopened} itens do material não abriram, e os exemplos não foram procurados neles por inteiro";
                defects.Add($"{place}{said}; inicie de novo e, se continuar, confira se as chaves do domínio estão instaladas e se a cadeia de custódia está íntegra");
            }
        }

        return defects.Count == 0 ? null : string.Join("; ", defects);
    }

    private static IEnumerable<string> DefectsOf(TaxonomyInForce loaded, IReadOnlyList<PreviousTaxonomyVersion> recorded) =>
        TaxonomyComparison.DefectsOf(loaded.Taxonomy, [.. recorded.Select(one => new RecordedCategories(one.Version, one.CategoryDigests))], recorded[0].Annotated)
            .Select(defect => $"domínio '{loaded.Domain.Name}', arquivo '{loaded.File}': {defect}");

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
            loaded.Taxonomy.Changes is { Count: > 0 } changes ? string.Join('\n', changes.Select(change => NameOf(change.Kind) + "/" + change.Category)) : null,
            loaded.Document);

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
