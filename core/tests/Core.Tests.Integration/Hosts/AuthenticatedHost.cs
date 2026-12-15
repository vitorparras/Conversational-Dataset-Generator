using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using Core.Host.Tests;
using Core.Persistence.Custody;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Integration.Privacy;
using Core.Tests.Support.Annotation;
using Core.Tests.Support.Audit;
using Core.Tests.Support.Custody;
using Core.Tests.Support.Harness;
using Core.Tests.Support.Net;
using Npgsql;

namespace Core.Tests.Integration.Hosts;

/// <summary>
/// The built host as its own process over a database of its own, migrated, holding one person with a password; the test enters once, when the host is up,
/// and every request it sends afterwards carries the session. The host, the database and the copy of the binary go with the object.
/// </summary>
internal sealed class AuthenticatedHost : IAsyncDisposable
{
    private const string Cookie = "__Host-sessao";
    private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(5);

    private readonly ScratchDatabase database;
    private readonly NpgsqlDataSource application;
    private readonly Process process;
    private readonly Task<string[]> streams;
    private readonly HttpClient client;
    private readonly HttpClient forms;
    private readonly DirectoryInfo? copy;

    internal AuthenticatedHost(ScratchDatabase database, NpgsqlDataSource application, HostSetup setup, Uri address)
    {
        this.database = database;
        this.application = application;
        Address = address;
        if (setup.SettingsJson is not null)
        {
            copy = Directory.CreateTempSubdirectory("zqx-host-copy-");
            foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory).Where(file => Path.GetFileName(file) != "primeira-pessoa.codigo"))
            {
                File.Copy(file, Path.Combine(copy.FullName, Path.GetFileName(file)));
            }

            File.WriteAllText(Path.Combine(copy.FullName, "appsettings.json"), setup.SettingsJson);
        }

        LogFile = setup.WithLogFile ? Path.Combine(Path.GetTempPath(), $"zqx-host-{Guid.NewGuid():N}.log") : null;
        process = Process.Start(StartInfo(setup, address, database.AppConnectionString, copy?.FullName, LogFile))
            ?? throw new InvalidOperationException("The host process did not start.");
        streams = Task.WhenAll(process.StandardError.ReadToEndAsync(CancellationToken.None), process.StandardOutput.ReadToEndAsync(CancellationToken.None));
        var handler = SharedTlsMaterial.PinnedHandler();
        handler.UseCookies = false;
        client = new HttpClient(handler) { BaseAddress = address };
        var unfollowed = SharedTlsMaterial.PinnedHandler();
        unfollowed.UseCookies = false;
        unfollowed.AllowAutoRedirect = false;
        forms = new HttpClient(unfollowed) { BaseAddress = address };
    }

    public Uri Address { get; }

    /// <summary>The file the host was asked to write its log to; null when it was not asked.</summary>
    public string? LogFile { get; }

    /// <summary>The connection string of the application's role on the database of the host.</summary>
    /// <summary>The identifier of the session the host opened for its person.</summary>
    public string Identifier { get; private set; } = string.Empty;

    public string ApplicationConnectionString => database.AppConnectionString;

    /// <summary>The connection string of the owner of the database of the host, which the tests read through.</summary>
    public string OwnerConnectionString => database.OwnerConnectionString;

    public string Name { get; } = $"zqx-pessoa-{Guid.NewGuid():N}";

    public string Password { get; } = $"zqx-{Guid.NewGuid():N}";

    /// <summary>What the log file holds so far; empty when the host was not asked to write one.</summary>
    public string LogText => LogFile is not null && File.Exists(LogFile) ? ReadShared(LogFile) : string.Empty;

    public static async Task<AuthenticatedHost> StartAsync(HostSetup setup, CancellationToken cancellationToken)
    {
        var database = await ScratchDatabase.MigratedAsync();
        var application = NpgsqlDataSource.Create(database.AppConnectionString);
        var host = new AuthenticatedHost(database, application, setup, new Uri($"https://127.0.0.1:{HostPort.Claim()}"));
        try
        {
            await host.PrepareAsync(setup, cancellationToken);
            return host;
        }
        catch
        {
            await host.DisposeAsync();
            throw;
        }
    }

    public Task<HttpResponseMessage> GetAsync(string route, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, route, json: null, cancellationToken);

    public Task<HttpResponseMessage> PostAsync(string route, string json, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, route, json, cancellationToken);

    /// <summary>The entry by name and password: the identifier of the session it opened, or null when the entry was refused.</summary>
    public async Task<string?> EnterAsync(string name, string password, CancellationToken cancellationToken)
    {
        using var response = await SendAsAsync(HttpMethod.Post, "/session", $$"""{"name":"{{name}}","password":"{{password}}"}""", session: null, cancellationToken);
        return response.IsSuccessStatusCode ? SessionIdentifier(response) : null;
    }

    private static string SessionIdentifier(HttpResponseMessage response)
    {
        var line = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        return line[(Cookie.Length + 1)..line.IndexOf(';', StringComparison.Ordinal)];
    }

    /// <summary>Runs the statement as the server's superuser connected to this host's database, for what neither the application nor the owner may arrange.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The statements are literals of the calling tests, never input.")]
    public async Task RunAsSuperuserAsync(string statement, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsSuperuserAsync(cancellationToken);
        await using var command = new NpgsqlCommand(statement, connection);
        _ = await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Reads one number with a query as the server's superuser, for what a test checks against the database and not against the host's own reading.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The queries are literals of the calling tests, never input.")]
    public async Task<long> NumberAsSuperuserAsync(string query, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsSuperuserAsync(cancellationToken);
        await using var command = new NpgsqlCommand(query, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    /// <summary>Reads one text with a query as the server's superuser, for what a test checks against the database and not against the host's own reading.</summary>
    [SuppressMessage("Security", "CA2100", Justification = "The queries are literals of the calling tests, never input.")]
    public async Task<string> TextAsSuperuserAsync(string query, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsSuperuserAsync(cancellationToken);
        await using var command = new NpgsqlCommand(query, connection);
        return Convert.ToString(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private async Task<NpgsqlConnection> OpenAsSuperuserAsync(CancellationToken cancellationToken)
    {
        var shared = await PostgresFixture.SharedAsync();
        var name = new NpgsqlConnectionStringBuilder(database.AppConnectionString).Database;
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(shared.SuperuserConnectionString) { Database = name, Pooling = false }.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <summary>Kills the host and its tree and hands over what it wrote to its output and error streams.</summary>
    public async Task<(string Stdout, string Stderr)> StopAsync()
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
        }

        var written = await streams.WaitAsync(DrainTimeout, CancellationToken.None);
        return (Stdout: written[1], Stderr: written[0]);
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        forms.Dispose();
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
        }

        _ = await Task.WhenAny(streams, Task.Delay(DrainTimeout, CancellationToken.None));
        process.Dispose();
        await application.DisposeAsync();
        await database.DisposeAsync();
        if (LogFile is not null)
        {
            File.Delete(LogFile);
        }

        copy?.Delete(recursive: true);
    }

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static ProcessStartInfo StartInfo(HostSetup setup, Uri address, string databaseConnectionString, string? binaryDirectory, string? logFile)
    {
        var database = new NpgsqlConnectionStringBuilder(databaseConnectionString);
        var directory = binaryDirectory ?? AppContext.BaseDirectory;
        var info = new ProcessStartInfo(Path.Combine(directory, OperatingSystem.IsWindows() ? "Core.Host.exe" : "Core.Host"))
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        HostEnvironment.Clean(info.Environment);

        info.Environment["DOTNET_ENVIRONMENT"] = "Development";
        info.Environment["CDG_Database__Host"] = $"{database.Host}:{database.Port}";
        info.Environment["CDG_Database__RootCertificateFile"] = database.RootCertificate;
        info.Environment["CDG_Database__Name"] = database.Database;
        info.Environment["CDG_Database__Username"] = database.Username;
        info.Environment["CDG_Database__Password"] = database.Password;
        foreach (var variable in setup.Environment)
        {
            info.Environment[variable.Key] = variable.Value;
        }

        foreach (var argument in Arguments(setup, address, logFile))
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    /// <summary>The defaults every test needs, less the keys the setup omits or gives itself, then the arguments the setup adds.</summary>
    private static List<string> Arguments(HostSetup setup, Uri address, string? logFile)
    {
        var defaults = new Dictionary<string, string>
        {
            ["Host:Urls"] = address.GetLeftPart(UriPartial.Authority),
            ["Installation:Kind"] = "demonstracao",
            ["Passwords:WorkFactor"] = setup.WorkFactor.ToString(CultureInfo.InvariantCulture),
            ["Passwords:ResetLinkLifetime"] = "01:00:00",
            ["Passwords:ResetLinkAddress"] = "https://cdg.example",
            ["Session:IdleTimeout"] = "00:30:00",
            ["Session:AbsoluteTimeout"] = "08:00:00",
            ["Grants:MaximumDays"] = "90",
            ["Grants:NoticeLead"] = "7",
            ["Annotation:DraftLifetime"] = "7.00:00:00",
            ["Ingestion:Conditions"] = "restrita,intermediaria,permissiva",
            ["Metrics:SmallSliceLimits"] = "zqx-domain-a=5,zqx-domain-b=5",
            ["Taxonomy:Folder"] = TaxonomyFiles.Folder,
            ["Custody:VerificationInterval"] = "00:05:00",
            ["Custody:SealSituation"] = "Manual",
            ["Custody:InstallationId"] = "11111111-1111-4111-8111-111111111111",
            ["Tls:CertificateFile"] = SharedTlsMaterial.CertificatePath,
            ["Tls:KeyFile"] = SharedTlsMaterial.KeyPath,
            ["Audit:ServerLogDirectory"] = ServerLogFiles.Shared,
            ["Audit:CompareInterval"] = "01:00:00",
            ["MasterKey:File"] = CustodyFiles.Shared.KeyPath,
            ["MasterKey:LabelsFile"] = CustodyFiles.Shared.LabelsPath,
            ["MasterKey:EpochsFile"] = CustodyFiles.Shared.EpochsPath,
        };
        if (setup.RealService)
        {
            defaults["LanguageService:Executable"] = LanguageServiceInterpreter.Path;
        }
        else
        {
            defaults["Recognizer:Kind"] = "fake";
            defaults["LanguageService:Executable"] = "zqx-never-started-7731";
        }

        if (logFile is not null)
        {
            defaults["Host:LogFile"] = logFile;
        }

        var given = setup.Arguments.Select(KeyOf).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. defaults.Where(entry => !given.Contains(entry.Key) && !setup.Omit.Contains(entry.Key)).Select(entry => $"--{entry.Key}={entry.Value}"),
            .. setup.Arguments,
        ];
    }

    private static string KeyOf(string argument) => argument.TrimStart('-')[..argument.TrimStart('-').IndexOf('=', StringComparison.Ordinal)];

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string route, string? json, CancellationToken cancellationToken) =>
        SendAsAsync(method, route, json, Identifier, cancellationToken);

    /// <summary>The form of the entry page as a browser sends it, with no session: the name and the password in the body of the post, and the page the host answers with.</summary>
    public async Task<HttpResponseMessage> PostEntryFormAsync(string name, string password, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["nome"] = name, ["senha"] = password });
        return await client.PostAsync(new Uri("/entrada", UriKind.Relative), content, cancellationToken);
    }

    /// <summary>A post with the session and the content given, such as the parts of a form with a file.</summary>
    public async Task<HttpResponseMessage> PostContentAsync(string route, HttpContent content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(route, UriKind.Relative)) { Content = content };
        request.Headers.Add("Cookie", $"{Cookie}={Identifier}");
        return await client.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// A form posted with the session identifier given, or none when it is null, by a client that asks for no page: the answer comes as the host gives it, a redirect not followed,
    /// so its address and the notice it leaves in a cookie can be read.
    /// </summary>
    public async Task<HttpResponseMessage> PostFormAsAsync(string route, IReadOnlyDictionary<string, string> fields, string? session, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(route, UriKind.Relative)) { Content = new FormUrlEncodedContent(fields) };
        if (session is not null)
        {
            request.Headers.Add("Cookie", $"{Cookie}={session}");
        }

        return await forms.SendAsync(request, cancellationToken);
    }

    /// <summary>A request carrying the session identifier given, or none when it is null.</summary>
    public async Task<HttpResponseMessage> SendAsAsync(HttpMethod method, string route, string? json, string? session, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(route, UriKind.Relative));
        if (session is not null)
        {
            request.Headers.Add("Cookie", $"{Cookie}={session}");
        }

        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        }

        return await client.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// What a start that never finished its round left to read: whether the host is still up, the steps the chain holds and the end of what the host wrote.
    /// It goes to the diagnostic messages of the test, beside the timeout that is thrown.
    /// </summary>
    private async Task<string> WhatTheStartLeftAsync()
    {
        var exited = process.HasExited ? $"exited with {process.ExitCode}" : "still running";
        var steps = string.Join(", ", await database.FirstColumnAsOwnerAsync("SELECT sequence || ':' || step FROM public.custody_event ORDER BY sequence"));
        var (stdout, stderr) = await StopAsync();
        return $"{Environment.NewLine}host: {exited}; chain: [{steps}]{Environment.NewLine}stdout (end): {End(stdout)}{Environment.NewLine}stderr (end): {End(stderr)}";
    }

    private static string End(string text) => text.Length <= 3000 ? text : text[^3000..];

    private async Task PrepareAsync(HostSetup setup, CancellationToken cancellationToken)
    {
        try
        {
            await StartupVerification.WaitUntilRecordedAsync(application, cancellationToken);
        }
        catch (TimeoutException)
        {
            TestContext.Current.SendDiagnosticMessage(await WhatTheStartLeftAsync());
            throw;
        }

        Task<PersonResult> Write(Func<Task<PersonResult>> change) => StartupVerification.WriteAsync(change, cancellationToken);

        var registry = new PersonRegistry(application);
        var credentials = new PersonCredentials(application, new PasswordDerivation(setup.WorkFactor));
        var created = await Write(() => registry.CreateAsync(new NewPerson(Name, setup.Function), CustodyAuthor.System, cancellationToken));
        var person = Done(created, "making the administrator").PersonId!.Value;
        var password = await Write(() => credentials.SetPasswordAsync(person, Password, CustodyAuthor.System, cancellationToken));
        _ = Done(password, "setting the password of the administrator");
        _ = await KeyedHost.StatusAsync(Address, process, cancellationToken);
        using var entry = new HttpRequestMessage(HttpMethod.Post, new Uri("/session", UriKind.Relative))
        {
            Content = new StringContent($$"""{"name":"{{Name}}","password":"{{Password}}"}""", Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        using var response = await client.SendAsync(entry, cancellationToken);
        Identifier = response.IsSuccessStatusCode
            ? SessionIdentifier(response)
            : throw new InvalidOperationException(
                $"The first entry of the administrator was answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(cancellationToken)}; {await OwnProcessStateAsync()}");
    }

    /// <summary>
    /// Whether the host's own process still runs a moment after a refused entry, or the code it ended with: a host that lost its port ends, and then the answer came from
    /// whoever holds the port. Only the state and the code leave, never what the host wrote, which may carry paths of the machine.
    /// </summary>
    private async Task<string> OwnProcessStateAsync()
    {
        try
        {
            await process.WaitForExitAsync(CancellationToken.None).WaitAsync(DrainTimeout, CancellationToken.None);
            return $"the host's own process exited with {process.ExitCode}";
        }
        catch (TimeoutException)
        {
            return "the host's own process is still running";
        }
    }

    private static PersonResult Done(PersonResult result, string step) =>
        result.Outcome == PersonOutcome.Done
            ? result
            : throw new InvalidOperationException($"The set-up stopped at {step}: the registry answered {result.Outcome}, and the entry that follows would be refused for it.");
}
