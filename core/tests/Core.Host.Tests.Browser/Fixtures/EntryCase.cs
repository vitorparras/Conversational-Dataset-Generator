using System.Diagnostics.CodeAnalysis;
using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Host.Screens;
using Core.Host.Tests.Browser.Trial;
using Core.Persistence.People;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests.Browser.Fixtures;

/// <summary>
/// The case of the pages of the entry and of the exit, behind the real session gate and over a migrated database of its own: the real store of credentials, the real delay of a refusal and the
/// real session store. The registry holds nobody, or the one person of <see cref="Name"/> with the password of the host, both made up for the run. The channel is told to be encrypted, which the
/// loopback of the test cannot be; the entry itself is untouched. <see cref="HoldNextPost"/> keeps the post of the form on the server, so that a test can look at what the browser does while
/// the answer has not come. The screens of the trial stand behind the same gate, so that a test can swap a region with a session that expired.
/// </summary>
internal sealed class EntryCase : IAsyncDisposable
{
    private readonly PostGate gate;
    private readonly DirectoryInfo folder;
    private readonly AheadClock clock;

    internal EntryCase(ScreenHost host, string name, DirectoryInfo folder, PostGate gate, AheadClock clock)
    {
        Host = host;
        Name = name;
        this.folder = folder;
        this.gate = gate;
        this.clock = clock;
    }

    /// <summary>The host of the case.</summary>
    public ScreenHost Host { get; }

    /// <summary>The address the server listens on.</summary>
    public Uri Address => Host.Address;

    /// <summary>The person of the run, who exists only when the case was started with one.</summary>
    public string Name { get; }

    /// <summary>The code that opens the registration of the first person, read where whoever administers the server reads it.</summary>
    public string Code => File.ReadAllText(Path.Combine(folder.FullName, FirstOperatorCodeFile.Name)).Trim();

    /// <summary>The password of the person of the run.</summary>
    public string Password => Host.Password;

    /// <summary>How many posts of the entry reached the server.</summary>
    public int Posts => gate.Posts;

    [SuppressMessage("Reliability", "CA2000", Justification = "The host goes to the case that is returned, which disposes it.")]
    public static async Task<EntryCase> StartAsync(bool withPerson, CancellationToken cancellationToken)
    {
        var name = $"zqx-pessoa-{Guid.NewGuid():N}";
        var folder = Directory.CreateTempSubdirectory("zqx-entrada-");
        var gate = new PostGate(request => request.Path.Equals(ScreenPaths.SignIn));
        var clock = new AheadClock();
        var host = await ScreenHost.StartAsync(
            new ScreenParts
            {
                WithPeople = false,
                Clock = clock,
                Services = (services, _) => services.AddHostedService(provider => provider.GetRequiredService<FirstOperatorOffer>()).AddSingleton(provider => new FirstOperatorOffer(
                    provider.GetRequiredService<OperatorAdministration>(), new FirstOperatorCodeFile(folder.FullName), provider.GetRequiredService<ILogger<FirstOperatorOffer>>())),
                Pipeline = (started, _) => Serve(started, gate),
                Finish = async started =>
                {
                    if (withPerson)
                    {
                        _ = await started.AddPersonAsync(name, PersonFunctions.Accepted[0], cancellationToken);
                    }
                },
                Disposing = gate.Release,
            },
            cancellationToken);
        return new EntryCase(host, name, folder, gate, clock);
    }

    private static void Serve(WebApplication started, PostGate gate)
    {
        ScreenHost.AsksOfTheBrowser(started);
        _ = started.Use(gate.ServeAsync);
        EntryRoutes.Use(started);
        SessionGate.Use(started);
        EntryRoutes.Map(started);
        ScreenAssets.Map(started);
        TrialRoutes.Map(started);
    }

    /// <summary>From now on the next post of the entry waits on the server until the test calls <see cref="Release"/>.</summary>
    public void HoldNextPost() => gate.Hold();

    public void Release() => gate.Release();

    /// <summary>Lets every session open pass the limit of inactivity, which leaves its cookie in the browser.</summary>
    public void ExpireSessions() => clock.Advance(TimeSpan.FromMinutes(31));

    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        folder.Delete(recursive: true);
    }
}
