using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>What is missing on the way into the entries and the doubts of the glossary and into the decisions on the criteria is refused by name, before any connection opens.</summary>
public sealed class GlossaryArgumentGuardTests
{
    [Fact]
    public async Task WhatIsMissingIsRefusedByName()
    {
        using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var content = custody.Content;
        var example = new ExampleCheck(dataSource, new ProtectedContentReader(dataSource, content, new CustodyChain(dataSource)));

        Assert.Equal(
            ["dataSource", "protectedContent", "draft", "dataSource", "protectedContent", "time", "dataSource", "protectedContent", "example"],
            [
                Assert.Throws<ArgumentNullException>(() => new CriterionDecisions(null!, content)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new CriterionDecisions(dataSource, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(
                    () => new CriterionDecisions(dataSource, content).RecordAsync(1, 1, null!, TestContext.Current.CancellationToken))).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryDoubts(null!, content, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryDoubts(dataSource, null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryDoubts(dataSource, content, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryEntries(null!, content, example)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryEntries(dataSource, null!, example)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryEntries(dataSource, content, null!)).ParamName,
            ]);
    }
}
