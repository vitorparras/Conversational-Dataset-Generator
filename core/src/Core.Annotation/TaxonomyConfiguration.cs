using Core.Platform.Configuration;

namespace Core.Annotation;

/// <summary>
/// The folder that holds one taxonomy file per domain, named after the domain: required to serve and to create a domain, with no default, since a taxonomy chosen here would be
/// one no domain declared. It is not among the keys the screen of the configuration changes, because a new file changes the version every annotation names.
/// </summary>
public static class TaxonomyConfiguration
{
    /// <summary>The key of the folder.</summary>
    public static string FolderPath => SectionName + ":" + FolderKey;

    private const string SectionName = "Taxonomy";
    private const string FolderKey = "Folder";
    private const string Accepted = "caminho absoluto da pasta com um arquivo <nome do domínio>.json por domínio, como /etc/cdg/taxonomia";

    /// <summary>The section of the modes that serve: the folder is required.</summary>
    public static ConfigurationSection Section => new(SectionName, [ConfigurationKey.Required(FolderKey)]);

    /// <summary>The section of the migration mode, which reads no taxonomy: the folder may be given, and is then judged, but is not required.</summary>
    public static ConfigurationSection SectionWhenMigrating => new(SectionName, [ConfigurationKey.Optional(FolderKey)]);

    /// <summary>A folder declared that is not an absolute path; none when none was declared.</summary>
    /// <param name="values">The effective values.</param>
    public static IReadOnlyList<ConfigurationProblem> Refusals(IReadOnlyDictionary<string, string> values) =>
        values.TryGetValue(FolderPath, out var declared) && !Path.IsPathRooted(declared)
            ? [new ConfigurationProblem(ConfigurationProblemKind.ValueNotAccepted, FolderPath, declared, [Accepted])]
            : [];

    /// <summary>The folder declared; null when the mode did not require it and none was given.</summary>
    /// <param name="values">The effective values, already judged.</param>
    public static string? Folder(IReadOnlyDictionary<string, string> values) => values.GetValueOrDefault(FolderPath);
}
