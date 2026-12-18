namespace Core.Agreement;

/// <summary>The items measured and the ones left out, each counted under one reason.</summary>
/// <param name="ReplicatedCounting">How the occurrences of the same message counted.</param>
/// <param name="Items">The items with two readings or more, all of them decided.</param>
/// <param name="SingleReading">The items with one reading, decided or not.</param>
/// <param name="Undecided">The items somebody read and did not decide.</param>
/// <param name="Replicated">The items another occurrence of the same message stands for.</param>
/// <param name="WholeMaterial">The annotations of a material as a whole, which no item holds.</param>
public sealed record AgreementBase(ReplicatedCounting ReplicatedCounting, int Items, int SingleReading, int Undecided, int Replicated, int WholeMaterial);
