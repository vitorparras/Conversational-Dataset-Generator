namespace Core.Persistence.Custody;

/// <summary>Who holds a guard now: the guard, the name of use of the person and since when.</summary>
/// <param name="Role">The guard.</param>
/// <param name="Name">The name of use of the person.</param>
/// <param name="Since">When the declaration was written, by the server's clock.</param>
public sealed record Custodian(CustodianRole Role, string Name, DateTimeOffset Since);
