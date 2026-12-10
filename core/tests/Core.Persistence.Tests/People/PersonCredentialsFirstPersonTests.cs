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
    private const string Password = "ZQX-SENHA-7590-A";
    private const int Factor = 2;

    [DatabaseFact]
    public async Task OnAnEmptyRegistryTheAdministratorIsMadeWithThePasswordAndBothActsAreInTheChain()
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);
        var name = PeopleDatabase.NewName();

        var id = PeopleDatabase.Id(await credentials.CreateFirstAsync(First(name), Password, TestContext.Current.CancellationToken));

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
        _ = PeopleDatabase.Id(await credentials.CreateFirstAsync(First(PeopleDatabase.NewName()), Password, TestContext.Current.CancellationToken));
        var before = await EventsAsync(database);

        var refused = await credentials.CreateFirstAsync(First(PeopleDatabase.NewName()), Password, TestContext.Current.CancellationToken);

        Assert.Equal((PersonOutcome.RegistryNotEmpty, 1L, 2L), (refused.Outcome, await database.CountAsync("person"), await database.CountAsync("person_change")));
        Assert.Equal(before, await EventsAsync(database));
    }

    [DatabaseFact]
    public async Task APasswordTheServerRefusesLeavesNobodyRegisteredAndTheWayInOpen()
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);
        await (await database.ScratchAsync()).RunAsOwnerAsync("ALTER TABLE public.person_credential ADD CONSTRAINT zqx_factor_floor CHECK (work_factor > 1000)");

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => credentials.CreateFirstAsync(First(PeopleDatabase.NewName()), Password, TestContext.Current.CancellationToken));

        Assert.True(await (await database.RegistryAsync()).IsEmptyAsync(TestContext.Current.CancellationToken));
        Assert.Equal((0L, string.Empty), (await database.CountAsync("person_change"), await EventsAsync(database)));
    }

    [DatabaseFact]
    public async Task AnEmptyPasswordAndANameWithSpaceAroundAreRefusedWritingNothing()
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);

        var blank = await credentials.CreateFirstAsync(First(PeopleDatabase.NewName()), string.Empty, TestContext.Current.CancellationToken);
        var spaced = await credentials.CreateFirstAsync(First(" zqx "), Password, TestContext.Current.CancellationToken);

        Assert.Equal((PersonOutcome.PasswordInvalid, PersonOutcome.NameInvalid, 0L), (blank.Outcome, spaced.Outcome, await database.CountAsync("person")));
    }

    [DatabaseFact]
    public async Task AFunctionOutsideThePolicyIsRefusedWritingNothing()
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);

        var refused = await credentials.CreateFirstAsync(new NewPerson(PeopleDatabase.NewName(), "Cozinheiro"), Password, TestContext.Current.CancellationToken);

        Assert.Equal((PersonOutcome.FunctionNotAccepted, 0L), (refused.Outcome, await database.CountAsync("person")));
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
            credentials.CreateFirstAsync(First(sameName ? name : $"{name}-{at}"), Password, TestContext.Current.CancellationToken)));

        Assert.Equal((1, 1L, 2L), (results.Count(result => result.Outcome == PersonOutcome.Done), await database.CountAsync("person"), await database.CountAsync("person_change")));
        Assert.All(results.Where(result => result.Outcome != PersonOutcome.Done), result => Assert.Contains(result.Outcome, new[] { PersonOutcome.RegistryNotEmpty, PersonOutcome.ChainBusy }));
    }

    [DatabaseFact]
    public async Task OneThatMeetsThePersonAnotherJustMadeWithTheSameNameIsToldTheRegistryIsNotEmpty()
    {
        await using var database = new PeopleDatabase();
        var credentials = await database.CredentialsAsync(Factor);
        var scratch = await database.ScratchAsync();
        var name = PeopleDatabase.NewName();
        await using var other = await Sql.OpenAsync(scratch.OwnerConnectionString);
        await using var held = await other.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using (var insert = new NpgsqlCommand("INSERT INTO public.person (name, function_name) VALUES (@name, @function)", other, held))
        {
            _ = insert.Parameters.AddWithValue("name", name);
            _ = insert.Parameters.AddWithValue("function", PersonFunctions.Administration);
            _ = await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var creating = credentials.CreateFirstAsync(First(name), Password, TestContext.Current.CancellationToken);
        await WaitToInsertAsync(new NpgsqlConnectionStringBuilder(scratch.OwnerConnectionString).Database!);
        await held.CommitAsync(TestContext.Current.CancellationToken);

        Assert.Equal((PersonOutcome.RegistryNotEmpty, 1L), ((await creating).Outcome, await database.CountAsync("person")));
    }

    private static NewPerson First(string name) => new(name, PersonFunctions.Administration);

    // The creation is past its check of an empty registry only once it waits on the name the other transaction holds.
    private static async Task WaitToInsertAsync(string databaseName)
    {
        await using var connection = new NpgsqlConnection((await PostgresFixture.SharedAsync()).SuperuserConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = @database AND wait_event_type = 'Lock' AND query LIKE '%INSERT INTO public.person (name%'", connection);
        _ = command.Parameters.AddWithValue("database", databaseName);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while ((long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))! == 0)
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The creation did not wait for the name the other transaction holds.");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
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
