using System.Globalization;
using System.Runtime.InteropServices;
using Core.Persistence.Tests.Fixtures;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The built host in a container of the network given, over the programs and the files of this machine at the same paths, so that what runs is what was built here and only the network differs.
/// </summary>
internal sealed class IsolatedHost : IAsyncDisposable
{
    private static readonly string[] Programs = ["/usr", "/opt", "/home"];
    private readonly IContainer container;

    private IsolatedHost(IContainer container) => this.container = container;

    internal static string Password { get; } = $"zqx-{Guid.NewGuid():N}";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Starts the container, where nothing runs yet, as the user of the tests, who alone reads the keys.</summary>
    /// <param name="network">The network mode of the container.</param>
    /// <param name="hidden">A folder the container sees empty; none when null.</param>
    internal static async Task<IsolatedHost> StartAsync(string network, string? hidden = null)
    {
        var user = File.ReadLines("/proc/self/status").Single(line => line.StartsWith("Uid:", StringComparison.Ordinal)).Split('\t')[1];
        var builder = new ContainerBuilder(await PostgresFixture.ImageAsync())
            .WithImagePullPolicy(_ => false)
            .WithEntrypoint("sleep", "infinity")
            .WithWorkingDirectory(AppContext.BaseDirectory)
            .WithEnvironment("HOME", Path.GetTempPath())
            .WithEnvironment("DOTNET_ENVIRONMENT", "Development")
            .WithEnvironment("DOTNET_ROOT", Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..")))
            .WithBindMount(Path.GetTempPath(), Path.GetTempPath(), AccessMode.ReadWrite)
            .WithCreateParameterModifier(asked => (asked.User, asked.StopSignal, asked.HostConfig!.NetworkMode) = (user, "SIGKILL", network));
        builder = Programs.Aggregate(builder, (made, folder) => made.WithBindMount(folder, folder, AccessMode.ReadOnly));
        var host = new IsolatedHost((hidden is null ? builder : builder.WithTmpfsMount(hidden)).Build());
        await host.container.StartAsync(Token);
        return host;
    }

    /// <summary>Runs a command in the container.</summary>
    internal Task<ExecResult> ExecAsync(params string[] command) => container.ExecAsync(command, Token);

    /// <summary>Runs the host with the variables and the arguments, and the password where it reads one.</summary>
    internal Task<ExecResult> RunAsync(IEnumerable<string> variables, IEnumerable<string> arguments) =>
        ExecAsync(["env", .. variables, "sh", "-c", "echo \"$0\" | \"$@\"", Password, Path.Combine(AppContext.BaseDirectory, "Core.Host"), .. arguments]);

    /// <summary>What the network of the container counts of what tried to leave: the packets with no route and every datagram, which a name is asked by.</summary>
    internal async Task<long> LeavingAsync()
    {
        var rows = (await ExecAsync("cat", "/proc/net/snmp", "/proc/net/snmp6")).Stdout.Split('\n')
            .Select(line => line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)).Where(row => row.Length > 0).ToLookup(row => row[0]);
        long Named(string protocol, string counter) => Number(rows[protocol].Last()[Array.IndexOf(rows[protocol].First(), counter)]);
        long Single(string counter) => Number(rows[counter].Single()[1]);
        return Named("Ip:", "OutNoRoutes") + Named("Udp:", "OutDatagrams") + Single("Ip6OutNoRoutes") + Single("Udp6OutDatagrams");
    }

    public ValueTask DisposeAsync() => container.DisposeAsync();

    private static long Number(string text) => long.Parse(text, CultureInfo.InvariantCulture);
}
