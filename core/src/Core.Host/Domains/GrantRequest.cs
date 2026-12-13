namespace Core.Host.Domains;

/// <summary>What the form of a grant sends, as typed.</summary>
/// <param name="Grantee">The name of use of the person granted.</param>
/// <param name="Function">The function held in the domain.</param>
/// <param name="Until">The last day, as the field of date sends it.</param>
/// <param name="Purpose">The purpose, in words.</param>
/// <param name="Term">The reference to the term signed.</param>
public sealed record GrantRequest(string Grantee, string Function, string Until, string Purpose, string Term);
