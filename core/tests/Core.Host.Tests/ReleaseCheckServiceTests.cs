using System.Net;
using Core.Export;
using Core.Host.Endpoints;
using Core.Host.Releasing;
using Core.Host.Screens;
using Core.Host.Tests.Releasing;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Core.Tests.Support.Custody;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The worker that checks the requests to export in the background: it gives each one its result and then waits; a request stays with none while the key is not read, and the next worker takes it;
/// a domain that fails does not hold the others; and its log never says a word of the material. The host as it is installed runs it. With no database it does nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReleaseCheckServiceTests
{
    private const string Results = "SELECT string_agg(domain_id || ':' || COALESCE(check_outcome, 'none'), ',' ORDER BY domain_id, id) FROM content.export_request";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WorkerChecksEveryRequestThatWaitsAndSaysNoWordOfTheMaterial()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await AskAsync(world);
        await AskAsync(world);
        var waiting = await world.Inner.ScalarAsync(Results);

        var lines = await RunUntilIdleAsync(world.Inner.Submissions.DataSource, world.Selections);

        Assert.Equal(("1:none,1:none", "1:clear,1:clear"), (waiting, await world.Inner.ScalarAsync(Results)));
        Assert.Equal(2, lines.Count(line => line.StartsWith("Information: Conferência da exportação: pedido", StringComparison.Ordinal)));
        Assert.All(lines, line => Assert.DoesNotContain("zqx", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task SetThatChangedAfterTheRequestIsToldAsChanged()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await AskAsync(world);
        await world.EmptyOneAsync();

        _ = await RunUntilIdleAsync(world.Inner.Submissions.DataSource, world.Selections);

        Assert.Equal("1:changed", await world.Inner.ScalarAsync(Results));
    }

    [DatabaseFact]
    public async Task HostAsItIsInstalledChecksTheRequestThatWaited()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await AskAsync(world);
        await RunInstalledWhileAsync(world, Results, "1:none");

        Assert.Equal("1:clear", await world.Inner.ScalarAsync(Results));
    }

    [DatabaseFact]
    public async Task RequestStaysWithNoResultWhileTheKeyIsNotReadAndTheNextWorkerChecksIt()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await AskAsync(world);
        var source = world.Inner.Submissions.DataSource;

        var unread = await RunUntilIdleAsync(source, KeylessOver(source));
        var waiting = await world.Inner.ScalarAsync(Results);
        _ = await RunUntilIdleAsync(source, world.Selections);

        Assert.Contains("chave mestra não foi lida", Assert.Single(unread), StringComparison.Ordinal);
        Assert.Equal(("1:none", "1:clear"), (waiting, await world.Inner.ScalarAsync(Results)));
    }

    [DatabaseFact]
    public async Task DomainThatFailsDoesNotHoldTheOthers()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await AskAsync(world);
        await AskInTheOtherDomainAsync(world);
        await RefuseTheFirstDomainAsync(world);

        var lines = await RunUntilIdleAsync(world.Inner.Submissions.DataSource, world.Selections);

        Assert.Equal("1:none,2:unread", await world.Inner.ScalarAsync(Results));
        Assert.Contains(lines, line => line.StartsWith("Error: Conferência da exportação interrompida no domínio 1: PostgresException P0001;", StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task DomainThatKeepsFailingIsTriedLessAndLessWithNoDelayOfTheOthers()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await AskAsync(world);
        await RefuseTheFirstDomainAsync(world);
        using var log = new RecordedLog();
        using var loggers = new LoggerFactory([log]);
        var clock = new ManualClock();
        using var worker = new ReleaseCheckService(new ReleaseCheckService.Parts(world.Inner.Submissions.DataSource, world.Selections), clock, loggers);
        await worker.StartAsync(Token);
        await IdleAsync(clock);

        await PassAsync(clock, TimeSpan.FromMinutes(10));
        var tries = log.Lines.Count(line => line.StartsWith("Error:", StringComparison.Ordinal));
        await AskInTheOtherDomainAsync(world);
        await PassAsync(clock, ReleaseCheckService.Pause);
        var other = await world.Inner.ScalarAsync(Results);
        await world.Inner.Submissions.Database.ExecuteAsSuperuserAsync("DROP TRIGGER zqx_refuse ON content.export_request");
        await PassAsync(clock, TimeSpan.FromMinutes(1));
        await worker.StopAsync(Token);

        // Of the 121 rounds of the ten minutes, the ones at 0, 5, 15, 35, 75, 155 and 315 seconds.
        Assert.Equal((7, "1:none,2:unread", "1:clear,2:unread"), (tries, other, await world.Inner.ScalarAsync(Results)));
        Assert.All(log.Lines, line => Assert.DoesNotContain("zqx", line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task DatabaseThatDoesNotAnswerIsToldByItsTypeAndTriedAgain()
    {
        await using var gone = NpgsqlDataSource.Create(UnreachableDatabase.ConnectionString);

        var lines = await RunUntilIdleAsync(gone, KeylessOver(gone));

        Assert.Equal("Error: Conferência da exportação: os domínios não foram lidos, falha NpgsqlException; nova tentativa no ciclo seguinte", Assert.Single(lines));
    }

    [DatabaseFact]
    public async Task RequestThatCannotBeCheckedIsToldByTheCodeOfTheDatabaseAndNotItsMessage()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await AskAsync(world);
        var source = world.Inner.Submissions.DataSource;

        var lines = await RunUntilIdleAsync(source, KeylessOver(source, _ => throw new FormatException("zqx", new PostgresException("zqx", "ERROR", "ERROR", "42P01"))));

        Assert.Equal("1:unread", await world.Inner.ScalarAsync(Results));
        Assert.EndsWith("não pôde ser conferido, falha FormatException 42P01", Assert.Single(lines, line => line.StartsWith("Error:", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.All(lines, line => Assert.DoesNotContain("zqx", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task DomainsThatTheDatabaseRefusesToReadAreToldByItsCodeAndNotItsMessage()
    {
        await using var world = await ReleaseWorld.StartAsync();
        await world.Inner.Submissions.Database.ExecuteAsSuperuserAsync("ALTER TABLE public.domain RENAME TO zqx_domain");

        var lines = await RunUntilIdleAsync(world.Inner.Submissions.DataSource, world.Selections);

        Assert.Equal("Error: Conferência da exportação: os domínios não foram lidos, falha PostgresException 42P01; nova tentativa no ciclo seguinte", Assert.Single(lines));
    }

    [Fact]
    public async Task WithNoDatabaseTheWorkerDoesNothingAndEnds()
    {
        using var loggers = new LoggerFactory();
        using var worker = new ReleaseCheckService(null, new ManualClock(), loggers);

        await worker.StartAsync(Token);
        await worker.ExecuteTask!.WaitAsync(Patience, Token);

        Assert.True(worker.ExecuteTask.IsCompletedSuccessfully);
    }

    /// <summary>The host as it is installed over the world, with what an export needs declared and the seal kept by a person, running until the query answers something else.</summary>
    internal static async Task RunInstalledWhileAsync(ReleaseWorld world, string query, string answer)
    {
        var address = HostProcess.FreeAddress();
        using var custody = new CustodyFiles();
        var domain = SubmissionWorld.NameOf(SubmissionWorld.Domain);
        var installed = world.Inner.Submissions.Installed(address, custody);
        var asked = installed with
        {
            Arguments =
            [
                .. installed.Arguments.Where(argument => !argument.StartsWith("--MasterKey:LabelsFile=", StringComparison.Ordinal)),
                $"--MasterKey:LabelsFile={custody.WriteText("labels-of-the-shift", string.Concat(ReleaseWorld.Labels.Select(label => label + "\n")))}",
                $"--{ReleaseConfiguration.MinimumItemsPath}={domain}=2",
                $"--{ReleaseConfiguration.MinimumOfEachPath}={domain}=1",
                $"--{ReleaseConfiguration.LargestRatioPath}={domain}=5",
            ],
        };

        using (await HostProcess.StartAsync(asked, address, HostProcess.StartupTimeout, Token))
        {
            var until = DateTimeOffset.UtcNow + Patience;
            while (await world.Inner.ScalarAsync(query) == answer && DateTimeOffset.UtcNow < until)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
            }
        }
    }

    private static ReleaseSelections KeylessOver(NpgsqlDataSource source, Func<string, ExportFloors>? floors = null) => new(
        source,
        new DomainShifts(source, new FailingKeySource(MasterKeyFailureKind.Absent)),
        new ReleaseTerms(TestConditions.Known.Names, floors ?? (_ => new ExportFloors(2, 1, 5)), "zqx-base", "0.0.0", "zqx-selo"),
        CompositionRoot.StepsOf());

    /// <summary>Runs the worker until it waits, which is when no domain had a request for it, and stops it: what it logged.</summary>
    internal static async Task<IReadOnlyList<string>> RunUntilIdleAsync(NpgsqlDataSource source, ReleaseSelections selections, ReleaseProduction? production = null)
    {
        using var log = new RecordedLog();
        using var loggers = new LoggerFactory([log]);
        var clock = new ManualClock();
        using var worker = new ReleaseCheckService(new ReleaseCheckService.Parts(source, selections) { Production = production }, clock, loggers);
        await worker.StartAsync(Token);
        await IdleAsync(clock);
        await worker.StopAsync(Token);
        return log.Lines;
    }

    private static async Task IdleAsync(ManualClock clock)
    {
        var until = DateTimeOffset.UtcNow + Patience;
        while (clock.Waiting == 0 && DateTimeOffset.UtcNow < until)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
        }

        Assert.Equal((1, (TimeSpan?)ReleaseCheckService.Pause), (clock.Waiting, clock.NextDue));
    }

    /// <summary>Lets the time pass one pause of the worker at a time, each with its round.</summary>
    private static async Task PassAsync(ManualClock clock, TimeSpan time)
    {
        for (var passed = TimeSpan.Zero; passed < time; passed += ReleaseCheckService.Pause)
        {
            clock.Advance(ReleaseCheckService.Pause);
            await IdleAsync(clock);
        }
    }

    /// <summary>The request of the first domain, copied to the other, which has nothing to gather.</summary>
    private static Task AskInTheOtherDomainAsync(ReleaseWorld world) => world.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
        "ALTER TABLE content.export_request DISABLE TRIGGER export_request_needs_event; SET session_replication_role = replica; CREATE TEMP TABLE zqx_other AS SELECT * FROM content.export_request WHERE domain_id = 1; UPDATE zqx_other SET id = id + 1, domain_id = 2; "
        + "INSERT INTO content.export_request OVERRIDING SYSTEM VALUE SELECT * FROM zqx_other; DROP TABLE zqx_other; RESET session_replication_role; "
        + "ALTER TABLE content.export_request ENABLE ALWAYS TRIGGER export_request_needs_event");

    private static Task RefuseTheFirstDomainAsync(ReleaseWorld world) => world.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
        "CREATE FUNCTION public.zqx_refuse() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'zqx'; END $$; "
        + "CREATE TRIGGER zqx_refuse BEFORE UPDATE ON content.export_request FOR EACH ROW WHEN (OLD.domain_id = 1) EXECUTE FUNCTION public.zqx_refuse()");

    private static async Task AskAsync(ReleaseWorld world) =>
        ReleaseWorld.AssertStatus(HttpStatusCode.SeeOther, await world.AnswerAsync(HttpMethod.Post, ScreenPaths.ReleaseNew, world.Inner.Curator, await ExportRouteTests.FormAsync(world)));
}
