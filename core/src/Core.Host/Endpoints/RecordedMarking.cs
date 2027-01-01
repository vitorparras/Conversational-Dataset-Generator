namespace Core.Host.Endpoints;

/// <summary>The annotation recorded, or the reading of an item by its spans: its identifier, the version of the taxonomy it was made under, and the principal with whether the tie derived it.</summary>
/// <param name="Id">The identifier of the annotation; of the reading, when spans were sent.</param>
/// <param name="Version">The version of the taxonomy in force when it was recorded.</param>
/// <param name="Principal">The principal; none when not decided, or when spans were sent, each with its own.</param>
/// <param name="PrincipalDerived">Whether the tie derived the principal; none as the principal is.</param>
/// <param name="Spans">How many spans were recorded with the reading; none when the annotation is of a whole.</param>
internal sealed record RecordedMarking(long Id, string Version, string? Principal, bool? PrincipalDerived, int? Spans);
