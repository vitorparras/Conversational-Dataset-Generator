namespace Core.Annotation;

/// <summary>A domain of the installation, whose taxonomy is the file with its name.</summary>
/// <param name="Id">The identifier of the domain.</param>
/// <param name="Name">The name of the domain.</param>
public sealed record TaxonomyDomain(int Id, string Name);
