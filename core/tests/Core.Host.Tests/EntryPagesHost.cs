using Core.Host.Endpoints;
using Core.Host.Operators;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>
/// The routes of the entry and of the exit in process, behind the real gate, over a database of their own that is migrated and holds nobody or one person with a
/// password that the test made up when it ran. The entry is the real one: the store of credentials, the delay and the record in the chain. What the host logs is kept.
/// The e-mail of the own account stands behind the gate as well, as a page that records what a form sends.
/// </summary>
internal sealed class EntryPagesHost : IAsyncDisposable
{
    private readonly TemporaryDirectory folder;

    internal EntryPagesHost(ScratchDatabase database, TemporaryDirectory folder, SessionedHost host, RecordedLog log)
    {
        Database = database;
        this.folder = folder;
        Host = host;
        Log = log;
    }

    public string Name { get; } = $"zqx-pessoa-{Guid.NewGuid():N}";

    public string Password { get; } = $"zqx-{Guid.NewGuid():N}";

    /// <summary>The file the host leaves the code of the first person in.</summary>
    public string CodeFile => Path.Combine(folder.Path, FirstOperatorCodeFile.Name);

    public ScratchDatabase Database { get; }

    public SessionedHost Host { get; }

    public RecordedLog Log { get; }

    /// <summary>The host with the registry empty, or holding the person of <see cref="Name"/> when <paramref name="withPerson"/> says so; with no code written when the folder is missing; the limits of the sessions run by the clock when one is given.</summary>
    public static async Task<EntryPagesHost> StartAsync(bool withPerson, CancellationToken cancellationToken, bool codeFolderMissing = false, TimeProvider? clock = null)
    {
        if (!DockerAvailability.ShouldRun)
        {
            Assert.Skip(DockerAvailability.SkipReason);
        }

        var database = await ScratchDatabase.MigratedAsync();
        var folder = new TemporaryDirectory();
        var log = new RecordedLog();
        var host = await SessionedHost.StartAsync(
            services => services.AddSingleton<ILoggerProvider>(log).AddSingleton(_ => NpgsqlDataSource.Create(database.AppConnectionString)).AddSingleton(SignInOf)
                .AddSingleton(AdministrationOf).AddSingleton(provider => new PersonEmails(provider.GetRequiredService<NpgsqlDataSource>())).AddHostedService(provider => provider.GetRequiredService<FirstOperatorOffer>())
                .AddSingleton(provider => new FirstOperatorOffer(
                    provider.GetRequiredService<OperatorAdministration>(),
                    new FirstOperatorCodeFile(codeFolderMissing ? Path.Combine(folder.Path, "zqx-ausente") : folder.Path),
                    provider.GetRequiredService<ILogger<FirstOperatorOffer>>())),
            routes =>
            {
                EntryRoutes.Map(routes);
                SessionEndpoint.Map(routes);
                AccountEmailEndpoint.Map(routes);
            },
            cancellationToken,
            EntryRoutes.Use,
            clock);
        var entry = new EntryPagesHost(database, folder, host, log);
        if (withPerson)
        {
            await entry.AddPersonAsync(cancellationToken);
        }

        return entry;
    }

    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        await Database.DisposeAsync();
        folder.Dispose();
    }

    private static OperatorAdministration AdministrationOf(IServiceProvider provider)
    {
        var source = provider.GetRequiredService<NpgsqlDataSource>();
        return new OperatorAdministration(new PersonRegistry(source), new PersonCredentials(source, new PasswordDerivation(1)), provider.GetRequiredService<SessionStore>(), new PersonNotices(source));
    }

    private static SignIn SignInOf(IServiceProvider provider)
    {
        var source = provider.GetRequiredService<NpgsqlDataSource>();
        return new SignIn(
            new PersonRegistry(source),
            new PersonCredentials(source, new PasswordDerivation(1)),
            provider.GetRequiredService<SessionStore>(),
            new SignInDelay(TimeProvider.System),
            new SignInRecord(new SignInAttempts(source), provider.GetRequiredService<ILoggerFactory>()));
    }

    private async Task AddPersonAsync(CancellationToken cancellationToken)
    {
        await using var source = NpgsqlDataSource.Create(Database.AppConnectionString);
        var created = await new PersonRegistry(source).CreateAsync(new NewPerson(Name, PersonFunctions.Accepted[0]), CustodyAuthor.System, cancellationToken);
        _ = await new PersonCredentials(source, new PasswordDerivation(1)).SetPasswordAsync(created.PersonId!.Value, Password, CustodyAuthor.System, cancellationToken);
    }
}
