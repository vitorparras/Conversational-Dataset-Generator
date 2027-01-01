using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.ServerGuarantees;
using Xunit.Sdk;
using Xunit.v3;

[assembly: TestCollectionOrderer(typeof(LongestCollectionFirst))]

namespace Core.Persistence.Tests.Fixtures;

/// <summary>Starts the longest class of the project before the others: begun in the middle of the run, it was still going, alone, after the others had ended.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "xunit creates the orderer.")]
internal sealed class LongestCollectionFirst : ITestCollectionOrderer
{
    public IReadOnlyCollection<TTestCollection> OrderTestCollections<TTestCollection>(IReadOnlyCollection<TTestCollection> testCollections)
        where TTestCollection : ITestCollection =>
        [.. testCollections.OrderByDescending(collection => collection.TestCollectionDisplayName.Contains(nameof(ContentAuditFidelityTests), StringComparison.Ordinal))];
}
