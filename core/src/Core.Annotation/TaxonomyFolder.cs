using System.Text;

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

    /// <summary>The defects of the file of a domain about to be created, without its name, which the creation does not print; empty when the file is valid.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="domain">The name of the domain.</param>
    public static IReadOnlyList<string> DefectsOf(string folder, string domain) => Read(folder, domain).Reading.Defects;

    private static (TaxonomyReading Reading, string File, string Digest, string Document) Read(string folder, string domain)
    {
        var file = FileOf(domain);
        if (file is null)
        {
            var unnamed = TaxonomyReading.Refused(["o nome do domínio não serve de nome de arquivo"]);
            return (unnamed, "-", "", "");
        }

        try
        {
            var content = File.ReadAllBytes(Path.Combine(folder, file));
            return (TaxonomyFile.Read(content), file, TaxonomyFile.DigestOf(content), Encoding.UTF8.GetString(content));
        }
        catch (Exception absent) when (absent is FileNotFoundException or DirectoryNotFoundException)
        {
            return (TaxonomyReading.Refused(["arquivo ausente"]), file, "", "");
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException)
        {
            return (TaxonomyReading.Refused(["o arquivo não pôde ser lido; confira a permissão de leitura dele"]), file, "", "");
        }
    }

    /// <summary>The taxonomies of every domain; empty, with the defects of all of them, when any one is refused.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="domains">The domains of the installation.</param>
    public static TaxonomyLoad Load(string folder, IEnumerable<TaxonomyDomain> domains)
    {
        var loaded = new List<TaxonomyInForce>();
        var defects = new List<string>();
        foreach (var domain in domains)
        {
            var (reading, file, digest, document) = Read(folder, domain.Name);
            defects.AddRange(reading.Defects.Select(defect => $"domínio '{domain.Name}', arquivo '{file}': {defect}"));
            if (reading.Taxonomy is { } taxonomy)
            {
                loaded.Add(new TaxonomyInForce(domain, file, digest, taxonomy, document));
            }
        }

        return defects.Count == 0 ? new TaxonomyLoad(loaded, []) : new TaxonomyLoad([], defects);
    }
}
