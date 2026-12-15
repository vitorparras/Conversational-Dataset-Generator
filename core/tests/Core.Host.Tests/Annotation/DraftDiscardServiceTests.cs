using Core.Host.Marking;
using Core.Persistence.Content.Drafting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests.Annotation;

/// <summary>
/// The discard of the drafts past their term as the root registers it: one service, which runs at the start and at each interval, tells a failure by its type and keeps the host up, and
/// does nothing without a database.
/// </summary>
public sealed class DraftDiscardServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly Dictionary<string, string> Values = new() { ["Suggestion:Kind"] = "none", [DraftConfiguration.LifetimePath] = "2.00:00:00" };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithoutADatabaseTheServiceEndsAtOnceAndQuietly()
    {
        using var log = new RecordedLog();
        await using var root = Root(source: null, TimeProvider.System, log);
        var service = Assert.Single(root.GetServices<IHostedService>().OfType<DraftDiscardService>());

        await service.StartAsync(Token);
        await service.ExecuteTask!.WaitAsync(Patience, Token);

        Assert.Null(root.GetService<AnnotationDrafts>());
        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
        Assert.Empty(log.Lines);
    }

    [Fact]
    public async Task RoundThatFailsIsToldByItsTypeAndTriedAgainAtTheNextIntervalWithTheHostUp()
    {
        var source = NpgsqlDataSource.Create("Host=localhost;Database=zqx;Username=zqx");
        await source.DisposeAsync();
        var clock = new TimerAnnouncingClock(Start);
        using var log = new RecordedLog();
        await using var root = Root(source, clock, log);
        var service = Assert.Single(root.GetServices<IHostedService>().OfType<DraftDiscardService>());

        await service.StartAsync(Token);
        await clock.TimerCreated.WaitAsync(Patience, Token);
        var first = log.Lines.ToList();
        clock.Advance(DraftDiscardService.Interval);
        await UntilAsync(() => log.Lines.Count == 2);
        await service.StopAsync(Token);

        var warning = Assert.Single(first);
        Assert.Equal(
            $"Warning: Os rascunhos de anotação vencidos não foram descartados, falha {typeof(ObjectDisposedException).FullName}; a próxima rodada tenta de novo",
            warning);
        Assert.Equal(warning, log.Lines[1]);
        Assert.False(service.ExecuteTask!.IsFaulted);
    }

    private static ServiceProvider Root(NpgsqlDataSource? source, TimeProvider clock, RecordedLog log)
    {
        var startup = new ServiceCollection();
        var services = new ServiceCollection()
            .AddSingleton((source is null ? startup : startup.AddSingleton(source)).BuildServiceProvider())
            .AddSingleton(clock)
            .AddLogging(builder => builder.AddProvider(log));
        CompositionRoot.AddMarking(services, Values);
        return services.BuildServiceProvider();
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
