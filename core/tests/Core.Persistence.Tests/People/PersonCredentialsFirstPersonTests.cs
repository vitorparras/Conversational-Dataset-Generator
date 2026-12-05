using System.Globalization;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.People;

/// <summary>
/// The first person made with a password in one transaction (issue 759): all of it or nobody, only while the registry has nobody, and the chain tells both acts as of the system.
/// </summary>
[Trait("Category", "Database")]
public sealed class PersonCredentialsFirstPersonTests
{
    // nosemgrep: secret-literal-csharp a synthetic password of this test, which hashes it into a throwaway database.
    private const string Password = "ZQX-SENHA-7590";
    private const int Factor = 2;

    [DatabaseFact]
    public async Task OnAnEmptyRegistryTheAdministratorIsMadeWithThePasswordAndBothActsAreInTheChain()
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);
        var name = PeopleDatabase.NewName();

        var id = PeopleDatabase.Id(await credentials.CreateFirstAsync(name, Password, TestContext.Current.CancellationToken));

        var person = (await database.PersonAsync(id))!;
        Assert.Equal((name, PersonFunctions.Administration, true), (person.Name, person.Function, person.Active));
        Assert.Equal(PasswordOutcome.Accepted, await credentials.VerifyAsync(id, Password, TestContext.Current.CancellationToken));
        Assert.Equal(["created", "password_set"], (await database.ChangesOfAsync(id)).Select(change => change.Kind));
        Assert.Equal($"person_created|{id}|system;person_password_set|{id}|system", await EventsAsync(database));
    }

    [DatabaseFact]
    public async Task WithSomeoneInTheRegistryNothingIsWritten()
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);
        _ = PeopleDatabase.Id(await credentials.CreateFirstAsync(PeopleDatabase.NewName(), Password, TestContext.Current.CancellationToken));
        var before = await EventsAsync(database);

        var refused = await credentials.CreateFirstAsync(PeopleDatabase.NewName(), Password, TestContext.Current.CancellationToken);

        Assert.Equal((PersonOutcome.RegistryNotEmpty, 1L, 2L), (refused.Outcome, await database.CountAsync("person"), await database.CountAsync("person_change")));
        Assert.Equal(before, await EventsAsync(database));
    }

    [DatabaseFact]
    public async Task APasswordTheServerRefusesLeavesNobodyRegisteredAndTheWayInOpen()
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);
        await (await database.ScratchAsync()).RunAsOwnerAsync("ALTER TABLE public.person_credential ADD CONSTRAINT zqx_factor_floor CHECK (work_factor > 1000)");

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => credentials.CreateFirstAsync(PeopleDatabase.NewName(), Password, TestContext.Current.CancellationToken));

        Assert.True(await (await database.RegistryAsync()).IsEmptyAsync(TestContext.Current.CancellationToken));
        Assert.Equal((0L, string.Empty), (await database.CountAsync("person_change"), await EventsAsync(database)));
    }

    [DatabaseFact]
    public async Task AnEmptyPasswordAndANameWithSpaceAroundAreRefusedWritingNothing()
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);

        var blank = await credentials.CreateFirstAsync(PeopleDatabase.NewName(), string.Empty, TestContext.Current.CancellationToken);
        var spaced = await credentials.CreateFirstAsync(" zqx ", Password, TestContext.Current.CancellationToken);

        Assert.Equal((PersonOutcome.PasswordInvalid, PersonOutcome.NameInvalid, 0L), (blank.Outcome, spaced.Outcome, await database.CountAsync("person")));
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SeveralAtOnceMakeOnePersonWithTheSameNameOrNot(bool sameName)
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);
        var name = PeopleDatabase.NewName();

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(at =>
            credentials.CreateFirstAsync(sameName ? name : $"{name}-{at}", Password, TestContext.Current.CancellationToken)));

        Assert.Equal((1, 1L, 2L), (results.Count(result => result.Outcome == PersonOutcome.Done), await database.CountAsync("person"), await database.CountAsync("person_change")));
        Assert.All(results.Where(result => result.Outcome != PersonOutcome.Done), result => Assert.Contains(result.Outcome, new[] { PersonOutcome.RegistryNotEmpty, PersonOutcome.ChainBusy }));
    }

    private static async Task<string> EventsAsync(PeopleDatabase database)
    {
        await using var connection = await Sql.OpenAsync((await database.ScratchAsync()).OwnerConnectionString);
        await using var command = new NpgsqlCommand(
            "SELECT coalesce(string_agg(concat_ws('|', step, item_id, coalesce(actor_person_id::text, 'system')), ';' ORDER BY sequence), '') FROM public.custody_event WHERE item_kind = 'person'",
            connection);
        return Convert.ToString(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), CultureInfo.InvariantCulture)!;
    }
}
