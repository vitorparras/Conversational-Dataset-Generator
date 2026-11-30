namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>The tests that read time on the clock run alone, after the others, so that no other test takes the processor or collects garbage while they read.</summary>
[CollectionDefinition(DisableParallelization = true)]
public sealed class CostCollection;
