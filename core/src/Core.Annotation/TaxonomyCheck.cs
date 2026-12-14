using Core.Platform.Startup;

namespace Core.Annotation;

/// <summary>
/// Loads the taxonomy of every domain of the database before the host serves (decision 0004), records the version of each, and keeps them in force; any defect, in any domain,
/// refuses the start, naming the domain, the file and the defect.
/// </summary>
public sealed class TaxonomyCheck : IStartupCheck
{
    private readonly Func<CancellationToken, Task<IReadOnlyList<TaxonomyDomain>>> domains;
    private readonly string folder;
    private readonly Func<IReadOnlyList<TaxonomyInForce>, CancellationToken, Task<string?>> record;
    private readonly TaxonomiesInForce inForce;

    /// <summary>The check over the domains of the database and the folder the configuration declares.</summary>
    /// <param name="domains">Lists the domains of the database.</param>
    /// <param name="folder">The folder of the files.</param>
    /// <param name="record">Records the versions loaded, all or none, and says why it refused; null when it recorded.</param>
    /// <param name="inForce">Where the taxonomies loaded are kept.</param>
    public TaxonomyCheck(
        Func<CancellationToken, Task<IReadOnlyList<TaxonomyDomain>>> domains, string folder, Func<IReadOnlyList<TaxonomyInForce>, CancellationToken, Task<string?>> record, TaxonomiesInForce inForce)
    {
        this.domains = domains;
        this.folder = folder;
        this.record = record;
        this.inForce = inForce;
    }

    /// <inheritdoc />
    public string Name => "Taxonomy";

    /// <inheritdoc />
    public async Task<CheckResult> RunAsync(CancellationToken cancellationToken)
    {
        var (loaded, defects) = TaxonomyFolder.Load(folder, await domains(cancellationToken).ConfigureAwait(false));
        if (defects.Count > 0)
        {
            return CheckResult.Failed(Name, $"nenhum domínio sobe: {string.Join("; ", defects)}", TaxonomyConfiguration.FolderPath);
        }

        if (await record(loaded, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return CheckResult.Failed(Name, $"nenhum domínio sobe: {refused}", TaxonomyConfiguration.FolderPath);
        }

        inForce.Keep(loaded);
        var versions = string.Join(", ", loaded.Select(taxonomy => $"{taxonomy.Domain.Name}={taxonomy.Taxonomy.Version} ({taxonomy.File}, sha256 {taxonomy.Digest})"));
        return CheckResult.Passed(Name, loaded.Count == 0 ? "nenhum domínio no banco" : $"taxonomia em vigor: {versions}", TaxonomyConfiguration.FolderPath);
    }
}
