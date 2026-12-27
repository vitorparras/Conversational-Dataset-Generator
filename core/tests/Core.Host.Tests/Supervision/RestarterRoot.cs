using Core.Host.Supervision;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests.Supervision;

/// <summary>The containers the restarter of the root is built from: the one of the host, with the clock of the test, over the one the checks left, whose database is declared and already closed.</summary>
internal static class RestarterRoot
{
    public static readonly IReadOnlyDictionary<string, string> Values = new Dictionary<string, string> { [LanguageServiceConfiguration.StartupTimeoutPath] = "120" };

    public static async Task<ServiceProvider> WithAsync(ServiceProcessWatch watch, LanguageServiceSupervisor supervisor, TimeProvider clock, RecordedLog log)
    {
        var source = NpgsqlDataSource.Create("Host=localhost;Database=zqx;Username=zqx");
        await source.DisposeAsync();
        var startup = new ServiceCollection().AddSingleton(watch).AddSingleton(supervisor).AddSingleton(source).BuildServiceProvider();
        return new ServiceCollection()
            .AddSingleton(startup)
            .AddSingleton(clock)
            .AddSingleton<IHostApplicationLifetime, ApplicationLifetime>()
            .AddLogging(builder => builder.AddProvider(log))
            .BuildServiceProvider();
    }
}
