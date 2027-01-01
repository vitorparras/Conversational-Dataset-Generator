using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Reading;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>What is missing on the way into the entries and the doubts of the glossary is refused by name, before any connection opens.</summary>
public sealed class GlossaryArgumentGuardTests
{
    [Fact]
    public void WhatIsMissingIsRefusedByName()
    {
        using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var content = custody.Content;
        var example = new ExampleCheck(dataSource, new ProtectedContentReader(dataSource, content, new CustodyChain(dataSource)));

        Assert.Equal(
            ["dataSource", "protectedContent", "time", "dataSource", "protectedContent", "dataSource", "protectedContent", "example"],
            [
                Assert.Throws<ArgumentNullException>(() => new GlossaryDoubts(null!, content, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryDoubts(dataSource, null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryDoubts(dataSource, content, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryEntries(null!, content)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryEntries(dataSource, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryChecking(null!, content, example)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryChecking(dataSource, null!, example)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new GlossaryChecking(dataSource, content, null!)).ParamName,
            ]);
    }

    [Fact]
    public void CheckOfTheExampleRefusesWhatIsMissingByName()
    {
        using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var reader = new ProtectedContentReader(dataSource, custody.Content, new CustodyChain(dataSource));

        Assert.Equal(
            ["dataSource", "reader", "dataSource", "protectedContent"],
            [
                Assert.Throws<ArgumentNullException>(() => new ExampleCheck(null!, reader)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExampleCheck(dataSource, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExampleWithholding(null!, custody.Content)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ExampleWithholding(dataSource, null!)).ParamName,
            ]);
    }

    [Fact]
    public async Task VersionMissingIsRefusedByName()
    {
        using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");

        var refused = await Assert.ThrowsAsync<ArgumentNullException>(() => ExampleCheck.RecordBackInUseAsync(dataSource, 1, null!, TestContext.Current.CancellationToken));

        Assert.Equal("back", refused.ParamName);
    }

    [Fact]
    public async Task DoubtWithoutATermIsRefusedByName()
    {
        using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var doubts = new GlossaryDoubts(dataSource, custody.Content, TimeProvider.System);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(
            ["doubt", "doubt.Term"],
            [
                (await Assert.ThrowsAsync<ArgumentNullException>(() => doubts.RaiseAsync(1, 1, null!, token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentException>(() => doubts.RaiseAsync(1, 1, new NewGlossaryDoubt(1, 1, " "), token))).ParamName,
            ]);
    }
}
