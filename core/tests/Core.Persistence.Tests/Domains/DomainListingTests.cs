using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Persistence.Tests.Domains;

/// <summary>The listing of the domains over the application's credential, in a migrated database of its own, so that the identifiers are the first ones.</summary>
[Trait("Category", "Database")]
public sealed class DomainListingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EveryDomainIsListedByIdWithItsNameAndTheInstantItWasCreated()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        await using var application = NpgsqlDataSource.Create(database.AppConnectionString);
        var custody = DerivationLabels.Of([.. DomainCreation.LabelsOf(1), .. DomainCreation.LabelsOf(2)]);
        var before = await NowAsync(owner);
        _ = await new DomainCreation(owner).CreateAsync("zqx-domain-a", custody, Token);
        _ = await new DomainCreation(owner).CreateAsync("zqx-domain-b", custody, Token);
        var after = await NowAsync(owner);

        var listed = await new DomainListing(application).ListAsync(Token);

        Assert.Equal([(1, "zqx-domain-a"), (2, "zqx-domain-b")], listed.Select(domain => (domain.Id, domain.Name)));
        Assert.All(listed, domain => Assert.InRange(domain.CreatedAt, before, after));
    }

    [DatabaseFact]
    public async Task NoDomainCreatedListsNone()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await using var application = NpgsqlDataSource.Create(database.AppConnectionString);

        var listed = await new DomainListing(application).ListAsync(Token);

        Assert.Empty(listed);
    }

    [Fact]
    public void AListingWithoutADataSourceIsADefect() => _ = Assert.Throws<ArgumentNullException>(() => new DomainListing(null!));

    private static async Task<DateTimeOffset> NowAsync(NpgsqlDataSource dataSource)
    {
        await using var command = dataSource.CreateCommand("SELECT now()");
        return new DateTimeOffset((DateTime)(await command.ExecuteScalarAsync(Token))!);
    }
}
