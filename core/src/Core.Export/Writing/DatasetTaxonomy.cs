namespace Core.Export.Writing;

/// <summary>The version of the taxonomy the set leaves under.</summary>
/// <param name="Document">The file of the version, as it was recorded.</param>
/// <param name="Withheld">The categories whose examples were taken from the screens, and which leave without them.</param>
public sealed record DatasetTaxonomy(string Document, IReadOnlyCollection<string> Withheld);
