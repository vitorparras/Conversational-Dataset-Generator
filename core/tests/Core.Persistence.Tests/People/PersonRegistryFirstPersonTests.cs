using Core.Persistence.Connection;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.People;

/// <summary>
/// Before the first person of the installation: whether the registry is empty, and the credential that connects told apart as the owner's or the application's.
/// </summary>
[Trait("Category", "Database")]
public sealed class PersonRegistryFirstPersonTests
{
    private static readonly string Annotation = PersonFunctions.Accepted[0];

    [DatabaseFact]
    public async Task TheRegistryIsEmptyUntilSomeoneIsMadeAndStaysNotEmptyWhenTheOnlyPersonIsDeactivated()
    {
        await using var database = new PeopleDatabase();
        var registry = await database.RegistryAsync();
        var before = await registry.IsEmptyAsync(TestContext.Current.CancellationToken);

        var id = PeopleDatabase.Id(await registry.CreateAsync(new NewPerson(PeopleDatabase.NewName(), Annotation), CustodyAuthor.System, TestContext.Current.CancellationToken));
        var made = await registry.IsEmptyAsync(TestContext.Current.CancellationToken);
        _ = await registry.DeactivateAsync(id, CustodyAuthor.System, TestContext.Current.CancellationToken);
        var deactivated = await registry.IsEmptyAsync(TestContext.Current.CancellationToken);

        Assert.Equal((true, false, false), (before, made, deactivated));
    }

    [DatabaseFact]
    public async Task TheOwnerOfTheSchemaIsToldFromTheApplicationAndADatabaseNotMigratedHasNoAnswer()
    {
        await using var migrated = await ScratchDatabase.MigratedAsync();
        await using var bare = await ScratchDatabase.CreateAsync();
        await using var owner = NpgsqlDataSource.Create(migrated.OwnerConnectionString);
        await using var application = NpgsqlDataSource.Create(migrated.AppConnectionString);
        await using var unmigrated = NpgsqlDataSource.Create(bare.AppConnectionString);

        var answers = (
            await OwnerCredentialCheck.HoldsTheSchemaAsync(owner, TestContext.Current.CancellationToken),
            await OwnerCredentialCheck.HoldsTheSchemaAsync(application, TestContext.Current.CancellationToken),
            await OwnerCredentialCheck.HoldsTheSchemaAsync(unmigrated, TestContext.Current.CancellationToken));

        Assert.Equal((true, false, null), answers);
    }
}
