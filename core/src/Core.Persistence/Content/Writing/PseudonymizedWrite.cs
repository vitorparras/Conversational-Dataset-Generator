namespace Core.Persistence.Content.Writing;

/// <summary>What became of a group of pseudonymized items: written, with their identifiers, or nothing written because some of their markers were held already, which are named.</summary>
/// <param name="ItemIds">The items written, in the order of the group; empty when none was.</param>
/// <param name="Taken">The markers held already in the installation, to be drawn again; empty when the items were written.</param>
public sealed record PseudonymizedWrite(IReadOnlyList<long> ItemIds, IReadOnlyList<string> Taken);
