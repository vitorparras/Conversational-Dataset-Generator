namespace Core.Host.Endpoints;

/// <summary>The annotation recorded: its identifier, the version of the taxonomy it was made under, and the principal with whether the tie derived it.</summary>
/// <param name="Id">The identifier of the annotation.</param>
/// <param name="Version">The version of the taxonomy in force when it was recorded.</param>
/// <param name="Principal">The principal; none when not decided.</param>
/// <param name="PrincipalDerived">Whether the tie derived the principal; none when not decided.</param>
internal sealed record RecordedAnnotation(long Id, string Version, string? Principal, bool? PrincipalDerived);
