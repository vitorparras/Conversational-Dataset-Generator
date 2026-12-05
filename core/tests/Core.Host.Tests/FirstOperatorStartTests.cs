using System.Net;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The built host as it is installed opens the registration of the first person (issue 759) when it starts with nobody registered, closes it once there is someone, and the next start takes away the
/// file of the code. It runs from a copy of its own, since every host started from the folder of the tests writes the same file.
/// </summary>
[Trait("Category", "Database")]
public sealed class FirstOperatorStartTests
{
    [DatabaseFact]
    public async Task TheInstalledHostOpensTheWayWithNobodyRegisteredAndClosesItOnceThereIsSomeone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = await ScratchDatabase.MigratedAsync();
        using var copy = new HostCopy(/*lang=json*/ "{}");
        var codeFile = Path.Combine(copy.Path, FirstOperatorCodeFile.Name);

        using (var host = await StartAsync(copy, database, cancellationToken))
        {
            Assert.Equal((HttpStatusCode.OK, true), (await StatusAsync(host, cancellationToken), File.Exists(codeFile)));
            await AddPersonAsync(database, cancellationToken);
            Assert.Equal((HttpStatusCode.NotFound, true), (await StatusAsync(host, cancellationToken), File.Exists(codeFile)));
        }

        using (var host = await StartAsync(copy, database, cancellationToken))
        {
            Assert.Equal((HttpStatusCode.NotFound, false), (await StatusAsync(host, cancellationToken), File.Exists(codeFile)));
        }
    }

    private static Task<HostProcess> StartAsync(HostCopy copy, ScratchDatabase database, CancellationToken cancellationToken)
    {
        var address = HostProcess.FreeAddress();
        var installation = copy.Installation(HostInstallation.UrlsArgument(address)) with { Environment = MigratedDatabase.VariablesOf(database) };
        return HostProcess.StartAsync(installation, address, HostProcess.StartupTimeout, cancellationToken);
    }

    private static async Task<HttpStatusCode> StatusAsync(HostProcess host, CancellationToken cancellationToken)
    {
        using var response = await host.GetAsync(ScreenPaths.FirstOperator, cancellationToken);
        return response.StatusCode;
    }

    private static async Task AddPersonAsync(ScratchDatabase database, CancellationToken cancellationToken)
    {
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var made = await new PersonRegistry(source).CreateAsync(new NewPerson($"zqx-pessoa-{Guid.NewGuid():N}", PersonFunctions.Accepted[0]), CustodyAuthor.System, cancellationToken);
        Assert.Equal(PersonOutcome.Done, made.Outcome);
    }
}
