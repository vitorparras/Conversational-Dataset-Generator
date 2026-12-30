using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Content;
using Npgsql;

namespace Core.Persistence.Tests.Reporting;

/// <summary>What is missing on the way into the replacement is refused by name, before any connection opens.</summary>
public sealed class ReplacementGuardTests
{
    [Fact]
    public void WhatIsMissingIsRefusedByName()
    {
        using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);

        Assert.Equal(
            ["dataSource", "content", "codePoints", "whole"],
            [
                Assert.Throws<ArgumentNullException>(() => new PseudonymizedReplacement(null!, custody.Content, text => [text], AsItIs)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new PseudonymizedReplacement(dataSource, null!, text => [text], AsItIs)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new PseudonymizedReplacement(dataSource, custody.Content, null!, AsItIs)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new PseudonymizedReplacement(dataSource, custody.Content, text => [text], null!)).ParamName,
            ]);
    }

    private static Range AsItIs(IReadOnlyList<string> points, Range span) => span;
}
