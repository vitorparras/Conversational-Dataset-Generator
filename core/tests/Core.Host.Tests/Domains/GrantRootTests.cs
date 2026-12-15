using Core.Host.Domains;
using Core.Platform.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace Core.Host.Tests.Domains;

/// <summary>
/// What the root builds and registers for the grants: the desk over the declared database with the limits of the configuration and the clock of the host, none without a database; and the service of
/// the warning, which keeps the host up whatever a round meets, tells the failure by its type in the log and tries again well before a day, and does nothing without a database.
/// </summary>
public sealed class GrantRootTests
{
    private const string Connection = "Host=localhost;Database=zqx;Username=zqx";
    private static readonly DateTimeOffset Start = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly string[] Unwarned = ["Warning: 2 concessões perto do fim não têm a quem avisar: quem concedeu não está ativo e o domínio não tem Curadoria ativa"];

    private static readonly Dictionary<string, string> Values = new()
    {
        [GrantLimitsConfiguration.MaximumDaysPath] = "45",
        [GrantLimitsConfiguration.NoticeLeadPath] = "6",
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DeskOfTheRootTakesTheLimitsOfTheConfigurationAndTheClockOfTheHost()
    {
        await using var source = NpgsqlDataSource.Create(Connection);
        await using var root = Root(source, new FakeTimeProvider(Start), log: null);

        var desk = GrantDesk.Of(root, Values);

        Assert.Equal((45, 6, new DateOnly(2027, 1, 28)), (desk.MaximumDays, desk.NoticeLeadDays, desk.LastDay));
    }

    [Fact]
    public async Task RootRegistersTheDeskWithTheLimitsOfTheConfigurationAndTheServiceOfTheWarning()
    {
        await using var source = NpgsqlDataSource.Create(Connection);
        var services = Services(source, new FakeTimeProvider(Start), log: null);
        CompositionRoot.AddGrants(services, Values);
        await using var root = services.BuildServiceProvider();

        var desk = root.GetRequiredService<GrantDesk>();

        Assert.Equal((45, 6), (desk.MaximumDays, desk.NoticeLeadDays));
        _ = Assert.Single(root.GetServices<IHostedService>().OfType<GrantEndingService>());
    }

    [Fact]
    public async Task DeskOfTheRootIsNoneWithoutADatabase()
    {
        await using var root = Root(source: null, new FakeTimeProvider(Start), log: null);

        Assert.Null(GrantDesk.Of(root, Values));
    }

    [Fact]
    public async Task ServiceWithoutADatabaseEndsAtOnceAndQuietly()
    {
        using var log = new RecordedLog();
        await using var root = Root(source: null, new FakeTimeProvider(Start), log);
        using var service = GrantEndingService.Of(root, Values);

        await service.StartAsync(Token);
        await service.ExecuteTask!.WaitAsync(Patience, Token);
        await service.StopAsync(Token);

        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task RoundThatMeetsAFailureNotForeseenIsLoggedByTypeAndTriedAgainAfterTheRetryWithTheHostUp()
    {
        var source = NpgsqlDataSource.Create(Connection);
        await source.DisposeAsync();
        var clock = new TimerAnnouncingClock(Start);
        using var log = new RecordedLog();
        await using var root = Root(source, clock, log);
        using var service = GrantEndingService.Of(root, Values);

        await service.StartAsync(Token);
        await clock.TimerCreated.WaitAsync(Patience, Token);
        var first = log.Lines.ToList();
        clock.Advance(TimeSpan.FromMinutes(15));
        await UntilAsync(() => log.Lines.Count == 4);
        await service.StopAsync(Token);

        string[] round =
        [
            $"Warning: O aviso de concessões perto do fim não rodou, falha {typeof(ObjectDisposedException).FullName}; a próxima rodada tenta de novo",
            $"Warning: A remoção das atribuições de concessões vencidas não rodou, falha {typeof(ObjectDisposedException).FullName}; a próxima rodada tenta de novo",
        ];
        Assert.Equal(round, first);
        Assert.Equal([.. round, .. round], log.Lines);
        Assert.False(service.ExecuteTask!.IsFaulted);
    }

    [Fact]
    public void GrantsWithNobodyToWarnAreToldByCountAndNothingElse()
    {
        using var log = new RecordedLog();
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(log));

        factory.CreateLogger<GrantEndingService>().EndingGrantsUnwarned(2);

        Assert.Equal(Unwarned, log.Lines);
    }

    private static ServiceProvider Root(NpgsqlDataSource? source, TimeProvider clock, RecordedLog? log) => Services(source, clock, log).BuildServiceProvider();

    private static IServiceCollection Services(NpgsqlDataSource? source, TimeProvider clock, RecordedLog? log)
    {
        var startup = new ServiceCollection();
        _ = source is null ? startup : startup.AddSingleton(source);
        return new ServiceCollection()
            .AddSingleton(startup.BuildServiceProvider())
            .AddSingleton(clock)
            .AddSingleton(new SessionStore(new SessionLifetimes(TimeSpan.FromMinutes(30), TimeSpan.FromHours(8)), clock))
            .AddLogging(builder => _ = log is null ? builder : builder.AddProvider(log));
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(Token);
        patience.CancelAfter(Patience);
        while (!done())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), patience.Token);
        }
    }
}
