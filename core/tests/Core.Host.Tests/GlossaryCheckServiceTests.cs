using System.Net;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Core.Tests.Support.Custody;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The worker that checks the entries of the glossary in the background: it ends the check of every domain and then waits; it reads no key while no entry waits, and the entry stays where it is
/// while the key is not read; a domain that fails does not hold the others, waits its pause to be tried again and holds the entries after the one that failed; and its log never says a word of an entry. The host as it is installed runs it. With no database it does nothing.
/// </summary>
[Trait("Category", "Database")]
public sealed class GlossaryCheckServiceTests
{
    private const string States = "SELECT string_agg(domain_id || ':' || state, ',' ORDER BY domain_id, id) FROM content.glossary_entry";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WorkerChecksTheEntriesOfEveryDomainAndSaysNoWordOfThem()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, world.Curator, "zqx-termo-um");
        await RecordAsync(world, world.Curator, "zqx-termo-dois");
        await RecordAsync(world, world.Other, "zqx-termo-tres");

        var lines = await RunUntilIdleAsync(world.Submissions.DataSource, new ReversalScreensWorld.MapKeySource());

        Assert.Equal("1:holds,1:holds,2:holds", await world.ScalarAsync(States));
        Assert.Equal(3, lines.Count(line => line.StartsWith("Information: Conferência do glossário: verbete", StringComparison.Ordinal)));
        Assert.All(lines, line => Assert.DoesNotContain("zqx", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task HostAsItIsInstalledChecksTheEntryThatWaited()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, world.Curator, "zqx-termo");
        var waiting = await world.ScalarAsync(States);
        var address = HostProcess.FreeAddress();
        using var custody = new CustodyFiles();

        using (await HostProcess.StartAsync(world.Submissions.Installed(address, custody), address, HostProcess.StartupTimeout, Token))
        {
            var until = DateTimeOffset.UtcNow + Patience;
            while (await world.ScalarAsync(States) == waiting && DateTimeOffset.UtcNow < until)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
            }
        }

        Assert.Equal(("1:checking", "1:holds"), (waiting, await world.ScalarAsync(States)));
    }

    [DatabaseFact]
    public async Task EntryStaysInTheQueueWhileTheKeyIsNotReadAndTheNextWorkerChecksIt()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var none = await RunUntilIdleAsync(world.Submissions.DataSource, new FailingKeySource(MasterKeyFailureKind.Absent));
        await RecordAsync(world, world.Curator, "zqx-termo");

        var clock = new ManualClock();
        var stops = new GlossaryCheckStops(clock);
        var unread = await RunUntilIdleAsync(world.Submissions.DataSource, new FailingKeySource(MasterKeyFailureKind.Absent), (clock, stops));
        var waiting = await world.ScalarAsync(States);
        _ = await RunUntilIdleAsync(world.Submissions.DataSource, new ReversalScreensWorld.MapKeySource());

        Assert.Empty(none);
        Assert.True(stops.IsStopped(1));
        Assert.Contains("chave mestra não foi lida", Assert.Single(unread), StringComparison.Ordinal);
        Assert.Equal(("1:checking", "1:holds"), (waiting, await world.ScalarAsync(States)));
    }

    [DatabaseFact]
    public async Task DomainThatFailsDoesNotHoldTheOthers()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, world.Curator, "zqx-termo-um");
        await RecordAsync(world, world.Other, "zqx-termo-dois");
        await SpoilFirstExampleAsync(world);

        var lines = await RunUntilIdleAsync(world.Submissions.DataSource, new ReversalScreensWorld.MapKeySource());

        Assert.Equal("1:checking,2:holds", await world.ScalarAsync(States));
        _ = Assert.Single(lines, IsInterruption);
    }

    [DatabaseFact]
    public async Task EntryWhoseExampleDoesNotOpenHoldsTheOnesAfterItAndIsTriedAgainOnlyAfterThePause()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await RecordAsync(world, world.Curator, "zqx-termo-um");
        await RecordAsync(world, world.Curator, "zqx-termo-dois");
        await SpoilFirstExampleAsync(world);
        var clock = new ManualClock();
        var stops = new GlossaryCheckStops(clock);

        var lines = await RunUntilIdleAsync(world.Submissions.DataSource, new ReversalScreensWorld.MapKeySource(), (clock, stops), rounds: 2);
        var held = await world.ScalarAsync(States);
        var stopped = stops.IsStopped(1);
        await SpoilFirstExampleAsync(world);
        clock.Advance(GlossaryCheckService.Pause);
        _ = await RunUntilIdleAsync(world.Submissions.DataSource, new ReversalScreensWorld.MapKeySource(), (clock, stops));

        Assert.Equal(2, lines.Count(IsInterruption));
        Assert.Equal(("1:checking,1:checking", true), (held, stopped));
        Assert.Equal(("1:holds,1:holds", false), (await world.ScalarAsync(States), stops.IsStopped(1)));
    }

    [Fact]
    public async Task DatabaseThatDoesNotAnswerIsToldByItsTypeAndTriedAgain()
    {
        await using var gone = NpgsqlDataSource.Create(UnreachableDatabase.ConnectionString);

        var lines = await RunUntilIdleAsync(gone, new FailingKeySource(MasterKeyFailureKind.Absent));

        Assert.Equal("Error: Conferência do glossário: os domínios não foram lidos, falha NpgsqlException; nova tentativa no ciclo seguinte", Assert.Single(lines));
    }

    [Fact]
    public async Task WithNoDatabaseTheWorkerDoesNothingAndEnds()
    {
        using var loggers = new LoggerFactory();
        using var worker = new GlossaryCheckService(null, new ManualClock(), loggers, new GlossaryCheckStops(new ManualClock()));

        await worker.StartAsync(Token);
        await worker.ExecuteTask!.WaitAsync(Patience, Token);

        Assert.True(worker.ExecuteTask.IsCompletedSuccessfully);
    }

    private static bool IsInterruption(string line) => line.StartsWith("Error: Conferência do glossário interrompida no domínio 1:", StringComparison.Ordinal);

    /// <summary>Changes one bit of the example of the oldest entry of the first domain, which then does not open; done again, it puts the bit back.</summary>
    private static Task SpoilFirstExampleAsync(ReversalScreensWorld world) => world.Submissions.Database.ExecuteAsSuperuserAsync(
        "ALTER TABLE content.glossary_entry DISABLE TRIGGER USER; "
        + "UPDATE content.glossary_entry SET example = set_byte(example, length(example) - 1, get_byte(example, length(example) - 1) # 1) "
        + "WHERE id = (SELECT min(id) FROM content.glossary_entry WHERE domain_id = 1); "
        + "ALTER TABLE content.glossary_entry ENABLE TRIGGER USER");

    /// <summary>Runs the worker until it waits, which is when no domain had a step to make, as many times as the rounds asked, a pause apart, and stops it: what it logged.</summary>
    private static async Task<IReadOnlyList<string>> RunUntilIdleAsync(NpgsqlDataSource source, IMasterKeySource key, (ManualClock Clock, GlossaryCheckStops Stops)? kept = null, int rounds = 1)
    {
        using var log = new RecordedLog();
        using var loggers = new LoggerFactory([log]);
        var clock = kept?.Clock ?? new ManualClock();
        using var worker = new GlossaryCheckService(new GlossaryCheckService.Parts(source, key), clock, loggers, kept?.Stops ?? new GlossaryCheckStops(clock));
        await worker.StartAsync(Token);
        await IdleAsync(clock);
        for (var round = 1; round < rounds; round++)
        {
            clock.Advance(GlossaryCheckService.Pause);
            await IdleAsync(clock);
        }

        Assert.Equal((1, (TimeSpan?)GlossaryCheckService.Pause), (clock.Waiting, clock.NextDue));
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
    }

    private static async Task RecordAsync(ReversalScreensWorld world, long person, string term)
    {
        Dictionary<string, string> typed = new(StringComparer.Ordinal)
        {
            [GlossaryEntryScreen.TermField] = term,
            [GlossaryEntryScreen.MeaningField] = "zqx-sentido",
            [GlossaryEntryScreen.ContextField] = "zqx-contexto",
            [GlossaryEntryScreen.ExampleField] = "zqx-exemplo",
        };
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Glossary, typed, person)).Status);
    }
}
