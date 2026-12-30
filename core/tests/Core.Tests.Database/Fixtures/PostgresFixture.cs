using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;
using DotNet.Testcontainers.Networks;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// The image built from tools/database, started once for the whole test run on first use, with the connection
/// strings of the roles app and owner, which ask for an encrypted channel with the server verified by the authority made for the run.
/// Testcontainers' reaper removes the container and the image when the run ends.
/// </summary>
internal sealed class PostgresFixture
{
    private const int ServerPort = 5432;
    private const string DatabaseName = "cdg";
    private const string TlsDirectory = "/etc/postgresql/tls/";
    private const uint ServerUser = 999;
    private const UnixFileModes Readable = UnixFileModes.UserRead | UnixFileModes.UserWrite | UnixFileModes.GroupRead | UnixFileModes.OtherRead;
    private const string SearchFiles = "find / \\( -path /proc -o -path /sys -o -path /dev \\) -prune -o -type f";
    private const string SearchReadable = " -readable -print0 2>/dev/null | xargs -0 -r grep -saoHP -e \"$1\"; true";
    private const string SearchScript = SearchFiles + SearchReadable;
    private const string SearchSinceScript = SearchFiles + " -newermt \"$2\"" + SearchReadable;

    // The kernel stamps a write with a clock coarser than the one date reads, so a file written right after the moment could bear an earlier time: starting sooner only widens the search.
    private const long StampMarginSeconds = 5;
    private static readonly TimeSpan HealthyWithin = TimeSpan.FromMinutes(3);

    private static readonly Lazy<Task<PostgresFixture>> Shared = new(StartAsync);

    private readonly IContainer container;

    private PostgresFixture(IContainer container, string appConnectionString, string ownerConnectionString, string superuserConnectionString)
    {
        this.container = container;
        AppConnectionString = appConnectionString;
        OwnerConnectionString = ownerConnectionString;
        SuperuserConnectionString = superuserConnectionString;
    }

    /// <summary>The application role: connects, owns nothing.</summary>
    public string AppConnectionString { get; }

    /// <summary>The role that owns the database and its schema.</summary>
    public string OwnerConnectionString { get; }

    /// <summary>The superuser, for a test to arrange what neither app nor owner may do; never the role a check runs as by default.</summary>
    public string SuperuserConnectionString { get; }

    /// <summary>The running database every test of the run shares; the first caller builds the image and starts it.</summary>
    public static Task<PostgresFixture> SharedAsync() => Shared.Value;

    private static async Task<PostgresFixture> StartAsync()
    {
        var reuse = DatabaseReuse.Token;
        var superuserPassword = reuse is null ? NewPassword() : DatabaseReuse.Password(reuse, "postgres");
        var ownerPassword = reuse is null ? NewPassword() : DatabaseReuse.Password(reuse, "owner");
        var appPassword = reuse is null ? NewPassword() : DatabaseReuse.Password(reuse, "app");
        var builder = (await ServerAsync(ServerCertificates.Issue(), reuse, (superuserPassword, ownerPassword, appPassword))).WithPortBinding(ServerPort, assignRandomHostPort: true);
        if (reuse is not null)
        {
            builder = builder.WithName(DatabaseReuse.ContainerName(reuse)).WithReuse(_ => reuse);
        }

        var container = builder.Build();
        await container.StartAsync();

        // A reused container keeps the authority of the run that created it, so the one the clients trust is read back from the server.
        var authority = Path.Combine(Path.GetTempPath(), "cdg-test-database-" + Path.GetRandomFileName() + ".crt");
        await File.WriteAllBytesAsync(authority, await container.ReadFileAsync(TlsDirectory + "root.crt"));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => File.Delete(authority);
        var fixture = new PostgresFixture(
            container,
            ConnectionString(container, "app", appPassword, authority),
            ConnectionString(container, "owner", ownerPassword, authority),
            ConnectionString(container, "postgres", superuserPassword, authority));
        if (reuse is not null)
        {
            await fixture.DropScratchDatabasesAsync();
        }

        return fixture;
    }

    /// <summary>A server of its own inside the network, with no port published and one password for every role; whoever starts it disposes of it.</summary>
    internal static async Task<IContainer> StartApartAsync(INetwork network, ServerCertificates certificates, string password)
    {
        var server = (await ServerAsync(certificates, reuse: null, (password, password, password))).WithNetwork(network).Build();
        await server.StartAsync(TestContext.Current.CancellationToken);
        return server;
    }

    /// <summary>The image of the server: the one already built, or the one built from tools/database.</summary>
    internal static async Task<IImage> ImageAsync(string? reuse = null) => PrebuiltImage.Name is { } named ? new DockerImage(named) : await BuildImageAsync(reuse);

    private static async Task<ContainerBuilder> ServerAsync(ServerCertificates certificates, string? reuse, (string Superuser, string Owner, string App) passwords) =>
        new ContainerBuilder(await ImageAsync(reuse))
            .WithImagePullPolicy(_ => false)
            .WithCommand(DatabaseReuse.ServerCommand(reuse))
            .WithEnvironment("POSTGRES_PASSWORD", passwords.Superuser)
            .WithEnvironment("DATABASE_OWNER_PASSWORD", passwords.Owner)
            .WithEnvironment("DATABASE_APP_PASSWORD", passwords.App)
            .WithResourceMapping(Encoding.ASCII.GetBytes(certificates.CertificatePem), FilePath.Of(TlsDirectory + "server.crt"), ServerUser, ServerUser, Readable)
            .WithResourceMapping(Encoding.ASCII.GetBytes(certificates.KeyPem), FilePath.Of(TlsDirectory + "server.key"), ServerUser, ServerUser, UnixFileModes.UserRead | UnixFileModes.UserWrite)
            .WithResourceMapping(Encoding.ASCII.GetBytes(certificates.AuthorityPem), FilePath.Of(TlsDirectory + "root.crt"), ServerUser, ServerUser, Readable)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilContainerIsHealthy(waitStrategyModifier: wait => wait.WithTimeout(HealthyWithin)));

    /// <summary>The image built from tools/database; named after the reuse token when the mutation step asked for one that outlives the run.</summary>
    private static async Task<IImage> BuildImageAsync(string? reuse)
    {
        var imageBuilder = new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(DatabaseTool.Directory)
            .WithDockerfile("Dockerfile");
        if (reuse is not null)
        {
            imageBuilder = imageBuilder.WithName(DatabaseReuse.ImageName(reuse)).WithDeleteIfExists(false).WithImageBuildPolicy(found => string.IsNullOrEmpty(found?.ID));
        }

        var image = imageBuilder.Build();
        await image.CreateAsync();
        return image;
    }

    /// <summary>What pg_dump, run inside the server as the superuser, writes for the database: schema, data and comments.</summary>
    public async Task<string> DumpAsync(string database)
    {
        var dump = await container.ExecAsync(["pg_dump", "--username=postgres", $"--dbname={database}", "--inserts"], TestContext.Current.CancellationToken);
        return dump.ExitCode == 0 ? dump.Stdout : throw new InvalidOperationException($"pg_dump exited with {dump.ExitCode}: {dump.Stderr}");
    }

    /// <summary>
    /// Every place in the file system of the server where the needles appear, read from inside it and by bytes, after a CHECKPOINT that forces the data files to disk:
    /// the data directory with the write-ahead log, the log directory and the rest of the container, but for the kernel's own trees. Exec runs as the user of the server,
    /// so files it may not read are left out of the search, as they would be to whoever stole only that user. An error of grep itself fails the search,
    /// so that an empty answer cannot be a search that did not run.
    /// </summary>
    public Task<IReadOnlyList<FileMatch>> ServerFilesHoldingAsync(IReadOnlyList<byte[]> needles)
    {
        ArgumentNullException.ThrowIfNull(needles);
        return SearchServerFilesAsync(needles, SearchScript);
    }

    /// <summary>
    /// The same search, over the files written since the moment: only for needles drawn after it, which no file left as it was before can hold. A file the server writes
    /// again afterwards, appended to or rewritten, bears the time of that write and is searched whole.
    /// </summary>
    public Task<IReadOnlyList<FileMatch>> ServerFilesWrittenSinceHoldingAsync(ServerMoment since, IReadOnlyList<byte[]> needles)
    {
        ArgumentNullException.ThrowIfNull(since);
        ArgumentNullException.ThrowIfNull(needles);
        return SearchServerFilesAsync(needles, SearchSinceScript, "@" + since.EpochSeconds.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>The moment now by the clock of the server, the one that stamps its files, moved back by the margin of that stamp.</summary>
    public async Task<ServerMoment> MomentAsync()
    {
        var now = await container.ExecAsync(["date", "+%s"], TestContext.Current.CancellationToken);
        return now.ExitCode == 0 && long.TryParse(now.Stdout.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? new ServerMoment(seconds - StampMarginSeconds)
            : throw new InvalidOperationException($"reading the clock of the server exited with {now.ExitCode}: {now.Stdout}{now.Stderr}");
    }

    private async Task<IReadOnlyList<FileMatch>> SearchServerFilesAsync(IEnumerable<byte[]> needles, string script, params string[] arguments)
    {
        await using (var connection = new NpgsqlConnection(SuperuserConnectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var checkpoint = new NpgsqlCommand("CHECKPOINT", connection);
            _ = await checkpoint.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var pattern = "(?:" + string.Join('|', needles.Select(needle => string.Concat(needle.Select(value => $"\\x{value:x2}")))) + ")";
        var search = await container.ExecAsync(["env", "LC_ALL=C", "sh", "-c", script, "sh", pattern, .. arguments], TestContext.Current.CancellationToken);
        return search.Stderr.Length == 0
            ? [.. search.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(MatchOf).OfType<FileMatch>()]
            : throw new InvalidOperationException($"the search of the server files failed: {search.Stderr}");
    }

    private static FileMatch? MatchOf(string line)
    {
        var colon = line.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? null : new FileMatch(line[..colon], line[(colon + 1)..]);
    }

    /// <summary>
    /// Everything the server wrote to its log directory so far, read inside the server: the csvlog files and the ones the collector keeps for
    /// what reaches the error stream. The directory is outside the data directory, as the image sets it.
    /// </summary>
    public async Task<string> ServerLogAsync()
    {
        var log = await container.ExecAsync(["sh", "-c", "cat /var/log/postgresql/*"], TestContext.Current.CancellationToken);
        return log.ExitCode == 0 ? log.Stdout : throw new InvalidOperationException($"reading the server log exited with {log.ExitCode}: {log.Stderr}");
    }

    /// <summary>
    /// A server that outlives its test run keeps the scratch databases of the tests a restart cut short; each test makes its own,
    /// so none of them is needed and none is left to the next run.
    /// </summary>
    private async Task DropScratchDatabasesAsync()
    {
        var names = new List<string>();
        await using (var connection = new NpgsqlConnection(SuperuserConnectionString))
        {
            await connection.OpenAsync();
            await using var list = new NpgsqlCommand("SELECT datname FROM pg_database WHERE datname LIKE 'zqx!_mig!_%' ESCAPE '!'", connection);
            await using var reader = await list.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                names.Add(reader.GetString(0));
            }
        }

        foreach (var name in names)
        {
            await ScratchDatabase.DropAsync(SuperuserConnectionString, name);
        }
    }

    /// <summary>One place a search of the server files found, and the bytes it matched there, as text.</summary>
    internal sealed record FileMatch(string Path, string Text);

    /// <summary>A moment by the clock of the server, in seconds since the epoch, as its files are stamped.</summary>
    internal sealed record ServerMoment(long EpochSeconds);

    private static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private static string ConnectionString(IContainer container, string role, string password, string authority) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = container.Hostname,
            Port = container.GetMappedPublicPort(ServerPort),
            Database = DatabaseName,
            Username = role,
            Password = password,
            SslMode = SslMode.VerifyFull,
            RootCertificate = authority,
        }.ConnectionString;
}
