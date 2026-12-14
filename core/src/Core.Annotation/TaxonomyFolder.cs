namespace Core.Annotation;

/// <summary>
/// Loads the taxonomy of every domain from the folder, each from the file with the name of the domain, all or none: a domain without a file, or with a file that has a defect,
/// keeps every domain down, so no domain works under a taxonomy while another cannot.
/// </summary>
public static class TaxonomyFolder
{
    private const string Extension = ".json";

    /// <summary>The name of the file of the taxonomy of a domain; null when the name of the domain cannot be the name of a file.</summary>
    /// <param name="domain">The name of the domain.</param>
    public static string? FileOf(string domain) =>
        domain is "." or ".." || domain.Length == 0 || domain.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || domain.IndexOfAny(['/', '\\']) >= 0
            ? null
            : domain + Extension;

    /// <summary>The taxonomy of one domain from the folder, or the defects that refuse it, each naming the domain and the file.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="domain">The name of the domain.</param>
    public static (TaxonomyReading Reading, string File, string Digest) LoadOne(string folder, string domain)
    {
        var file = FileOf(domain);
        if (file is null)
        {
            return (Refused(domain, "-", "o nome do domínio não serve de nome de arquivo"), "-", "");
        }

        var path = Path.Combine(folder, file);
        if (!File.Exists(path))
        {
            return (Refused(domain, file, $"arquivo ausente em {folder}"), file, "");
        }

        var content = File.ReadAllBytes(path);
        var reading = TaxonomyFile.Read(content);
        return (reading.Taxonomy is null ? Refused(domain, file, reading.Defects) : reading, file, TaxonomyFile.DigestOf(content));
    }

    /// <summary>The taxonomies of every domain; empty, with the defects of all of them, when any one is refused.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="domains">The domains of the installation.</param>
    public static (IReadOnlyList<TaxonomyInForce> InForce, IReadOnlyList<string> Defects) Load(string folder, IEnumerable<TaxonomyDomain> domains)
    {
        var loaded = new List<TaxonomyInForce>();
        var defects = new List<string>();
        foreach (var domain in domains)
        {
            var (reading, file, digest) = LoadOne(folder, domain.Name);
            defects.AddRange(reading.Defects);
            if (reading.Taxonomy is { } taxonomy)
            {
                loaded.Add(new TaxonomyInForce(domain, file, digest, taxonomy));
            }
        }

        return defects.Count == 0 ? (loaded, []) : ([], defects);
    }

    private static TaxonomyReading Refused(string domain, string file, params IReadOnlyList<string> defects) =>
        TaxonomyReading.Refused([.. defects.Select(defect => $"domínio '{domain}', arquivo '{file}': {defect}")]);
}
