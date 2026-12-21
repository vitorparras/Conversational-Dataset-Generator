namespace Core.Persistence.Content.Arbitrating;

/// <summary>What one person first said of an item in a campaign, in codes, as the database keeps it.</summary>
/// <param name="Id">The identifier of the annotation.</param>
/// <param name="AuthorId">The person who made it.</param>
/// <param name="Categories">The categories; none when the person did not decide.</param>
/// <param name="Principal">The principal category; null when the person did not decide.</param>
/// <param name="PrincipalDerived">Whether a tie derived the principal, instead of the person choosing it.</param>
/// <param name="Axes">The value along each dimension, both in codes.</param>
public sealed record AnnotationReading(
    long Id, long AuthorId, IReadOnlyList<string> Categories, string? Principal, bool PrincipalDerived, IReadOnlyDictionary<string, string> Axes);
