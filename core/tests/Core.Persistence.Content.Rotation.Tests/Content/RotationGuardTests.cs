using Core.Persistence.Content.Rotation;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>What the rewrap of a domain and the rotation of the epoch refuse on the way in, by name and before any connection opens.</summary>
public sealed class RotationGuardTests
{
    private const int Whole = 500;

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task TheStatusOfADomainThatIsNotPositiveIsRefusedByTheDomainParameterBeforeAnyConnectionOpens(int domainId)
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);

        var refused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new DomainRewrap(dataSource, Whole).StatusAsync(domainId, custody.Labels, TestContext.Current.CancellationToken));

        Assert.Equal("domainId", refused.ParamName);
    }

    [Fact]
    public async Task ArgumentsAreRefusedByNameBeforeAnyConnectionOpens()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var rewrap = new DomainRewrap(dataSource, Whole);
        var token = TestContext.Current.CancellationToken;

        var names = new[]
        {
            Assert.Throws<ArgumentNullException>(() => new DomainRewrap(null!, Whole)).ParamName,
            Assert.Throws<ArgumentOutOfRangeException>(() => new DomainRewrap(dataSource, 0)).ParamName,
            (await Assert.ThrowsAsync<ArgumentNullException>(() => rewrap.RewrapAsync(1, null!, custody.Labels, token))).ParamName,
            (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => rewrap.RewrapAsync(0, custody.Keys, custody.Labels, token))).ParamName,
            (await Assert.ThrowsAsync<ArgumentNullException>(() => rewrap.RewrapAsync(1, custody.Keys, null!, token))).ParamName,
            (await Assert.ThrowsAsync<ArgumentNullException>(() => rewrap.StatusAsync(1, null!, token))).ParamName,
        };

        Assert.Equal(["dataSource", "batch", "keys", "domainId", "loaded", "loaded"], names);
    }

    [Fact]
    public void NullArgumentsAreRefusedByName()
    {
        using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);

        Assert.Equal(
            ["dataSource", "keys"],
            [
                Assert.Throws<ArgumentNullException>(() => new EpochRotation(null!, custody.Keys)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new EpochRotation(dataSource, null!)).ParamName,
            ]);
    }
}
