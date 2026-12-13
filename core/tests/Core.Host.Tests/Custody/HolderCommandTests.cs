using Core.Host.Domains;
using Core.Host.Operators;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Startup;
using Npgsql;

namespace Core.Host.Tests.Custody;

/// <summary>
/// The declaration by the command against the database (#1261): the owner credential declares the holder of a guard, and the same person is refused the other guard with the
/// code of the refusal, writing nothing and naming nobody; the credential of the application is refused with the code of the configuration, writing nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class HolderCommandTests
{
    private const string Holder = "zqx-guardia";

    [DatabaseFact]
    public async Task DeclareCommandRefusesTheSamePersonInBothRoles()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{Holder}', 'Administração técnica')");
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        var person = (await new PersonRegistry(owner).IdOfAsync(Holder, TestContext.Current.CancellationToken))!.Value;

        var (keyCode, _) = await CommandAsync(owner, CustodianRole.Key, person);
        var (databaseCode, said) = await CommandAsync(owner, CustodianRole.Database, person);

        Assert.Equal((ExitCode.Success, ExitCode.CustodianRefused), (keyCode, databaseCode));
        Assert.Contains("nada foi gravado", said, StringComparison.Ordinal);
        Assert.Contains("já responde pela chave da reversão", said, StringComparison.Ordinal);
        Assert.DoesNotContain(Holder, said, StringComparison.Ordinal);
        Assert.Equal(["key"], await database.FirstColumnAsOwnerAsync("SELECT role FROM public.custodian"));
    }

    [DatabaseFact]
    public async Task DeclareCommandWithTheApplicationCredentialExitsWith78AndWritesNothing()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync($"INSERT INTO public.person (name, function_name) VALUES ('{Holder}', 'Administração técnica')");
        await using var owner = NpgsqlDataSource.Create(database.OwnerConnectionString);
        await using var application = NpgsqlDataSource.Create(database.AppConnectionString);
        var person = (await new PersonRegistry(owner).IdOfAsync(Holder, TestContext.Current.CancellationToken))!.Value;

        var (code, said) = await CommandAsync(application, CustodianRole.Key, person);

        Assert.Equal(ExitCode.ConfigurationRefused, code);
        Assert.Contains("nada foi gravado: a credencial dada não é a de dono do banco", said, StringComparison.Ordinal);
        Assert.Equal(["0", "0"], await database.FirstColumnAsOwnerAsync(
            "SELECT count(*)::text FROM public.custodian UNION ALL SELECT count(*)::text FROM public.custody_event WHERE step = 'declare_custodian'"));
    }

    private static async Task<(ExitCode Code, string Said)> CommandAsync(NpgsqlDataSource owner, CustodianRole role, long person)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await HolderMode.WriteAsync(owner, new HolderMode.Request(role, person), new DomainGenerationMode.Words(output, error));
        return (code, $"{output}{error}");
    }
}
