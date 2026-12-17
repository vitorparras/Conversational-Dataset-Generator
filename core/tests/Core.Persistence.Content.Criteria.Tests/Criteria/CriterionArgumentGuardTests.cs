using Core.Persistence.Content.Criteria;
using Core.Persistence.Tests.Content;
using Npgsql;

namespace Core.Persistence.Tests.Criteria;

/// <summary>What is missing on the way into the decisions on the criteria is refused by name, before any connection opens.</summary>
public sealed class CriterionArgumentGuardTests
{
    [Fact]
    public async Task WhatIsMissingIsRefusedByName()
    {
        using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var content = custody.Content;

        Assert.Equal(
            ["dataSource", "protectedContent", "draft"],
            [
                Assert.Throws<ArgumentNullException>(() => new CriterionDecisions(null!, content)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new CriterionDecisions(dataSource, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(
                    () => new CriterionDecisions(dataSource, content).RecordAsync(1, 1, null!, TestContext.Current.CancellationToken))).ParamName,
            ]);
    }
}
