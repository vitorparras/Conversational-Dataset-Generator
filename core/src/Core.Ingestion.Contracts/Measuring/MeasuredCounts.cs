namespace Core.Ingestion.Contracts.Measuring;

/// <summary>The counts of a measurement the agreement screen tells, over the items of the campaign more than one person read.</summary>
/// <param name="Items">The items measured.</param>
/// <param name="Diverged">Of them, the ones whose readings diverged, resolved or not: the rate of agreement gives them, and it always shows.</param>
/// <param name="SingleReading">The items with one reading; none when hidden.</param>
/// <param name="Undecided">The items somebody did not decide; none when hidden.</param>
/// <param name="Replicated">The items another occurrence of the same message stands for; none when hidden.</param>
/// <param name="EveryReplicated">Whether every occurrence of the same message was measured, instead of one.</param>
public sealed record MeasuredCounts(long Items, long Diverged, long? SingleReading, long? Undecided, long? Replicated, bool EveryReplicated);
