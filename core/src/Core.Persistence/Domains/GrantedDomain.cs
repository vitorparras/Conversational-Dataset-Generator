namespace Core.Persistence.Domains;

/// <summary>A domain granted to a person, valid and not revoked, with the function the person holds there.</summary>
/// <param name="Name">The name of the domain.</param>
/// <param name="Function">The function held in the domain: the one of the grant, or, for a grant written before grants declared one, the one of the registry.</param>
public sealed record GrantedDomain(string Name, string Function);
