namespace Core.Tests.Support.Annotation;

/// <summary>
/// The folder of the synthetic taxonomies, one file for each domain the worlds of the tests create, copied beside the tests so that every host started by them finds one file
/// for each of its domains, as the start demands.
/// </summary>
public static class TaxonomyFiles
{
    /// <summary>The folder, absolute, as the host is told to read it.</summary>
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "taxonomy");
}
