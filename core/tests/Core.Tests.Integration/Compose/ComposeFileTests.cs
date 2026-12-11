using System.Text.RegularExpressions;
using Core.Persistence.Tests.Fixtures;
using Core.Tests.Integration.Fixtures;

namespace Core.Tests.Integration.Compose;

/// <summary>What the compose of the repository root promises (issue 1111): the hardening of every container, the passwords as
/// files, the encrypted channel to the database and the example that fills it, checked without Docker.</summary>
public sealed partial class ComposeFileTests
{
    private const string Tls = "tls";

    private const string Completed = "condition: service_completed_successfully";

    private static readonly IReadOnlyList<string> Lines = DatabaseTool.ReadRepositoryLines("compose.yml");

    private static readonly IReadOnlyList<string> Example = DatabaseTool.ReadRepositoryLines(".env.example");

    private static IEnumerable<string> Services => ComposeEntries.Names(Lines, "services");

    private static string Text => string.Join('\n', Lines);

    [Fact]
    public void ComposeRunsTheDatabaseTheLanguageServiceFolderAndTheCore()
    {
        Assert.Equal([Tls, "database", "language-service", "migrate", "core"], Services);
    }

    [Fact]
    public void EveryServiceForbidsNewPrivilegesAndDropsEveryCapability()
    {
        Assert.All(Services, name =>
        {
            var service = ComposeEntries.Service(Lines, name);
            Assert.Equal(["no-new-privileges:true"], ComposeEntries.Under(service, "security_opt"));
            Assert.Equal(["ALL"], ComposeEntries.Under(service, "cap_drop"));
        });
    }

    /// <summary>Copying the pairs with the owner and mode the server and the core demand needs the change of owner, and reading
    /// the files of the operator, which are theirs and closed to others, needs the reading past the mode.</summary>
    [Fact]
    public void OnlyTheTlsServiceAddsCapabilitiesAndOnlyTheChangeOfOwnerAndTheReadingOfTheSourceFiles()
    {
        Assert.Equal([Tls], Services.Where(name => ComposeEntries.Service(Lines, name).Any(line => line.Trim() == "cap_add:")));
        Assert.Equal(["CHOWN", "DAC_READ_SEARCH"], ComposeEntries.Under(ComposeEntries.Service(Lines, Tls), "cap_add"));
    }

    [Fact]
    public void OnlyTheTlsServiceRunsAsRootAndTheOthersAsTheUserOfTheirImage()
    {
        Assert.Equal([Tls], Services.Where(name => ComposeEntries.Service(Lines, name).Any(line => line.Trim().StartsWith("user:", StringComparison.Ordinal))));
        Assert.Contains("    user: root", ComposeEntries.Service(Lines, Tls));
    }

    [Fact]
    public void EveryServiceRunsOnAReadOnlyRootFilesystemWithLimitsOfMemoryProcessorAndProcesses()
    {
        Assert.All(Services, name =>
        {
            var service = ComposeEntries.Service(Lines, name);
            Assert.Contains("    read_only: true", service);
            Assert.Single(service, line => MemoryLimit().IsMatch(line));
            Assert.Single(service, line => ProcessorLimit().IsMatch(line));
            Assert.Single(service, line => ProcessLimit().IsMatch(line));
        });
    }

    [Fact]
    public void EverySecretComesFromAVariableAndNoServiceTakesAPasswordInItsEnvironment()
    {
        var secrets = ComposeEntries.Section(Lines, "secrets").Where(line => line.StartsWith("    ", StringComparison.Ordinal));
        var environments = Services.SelectMany(name => Entries(ComposeEntries.Service(Lines, name), "environment"));

        Assert.NotEmpty(secrets);
        Assert.All(secrets, line => Assert.Matches(@"^    environment: \w+_PASSWORD$", line));
        Assert.Contains(environments, entry => PasswordKey().IsMatch(entry));
        Assert.All(environments.Where(entry => PasswordKey().IsMatch(entry)), entry => Assert.Matches(@"^\w+_PASSWORD_FILE: /run/secrets/\w+$", entry));
        Assert.DoesNotContain("CDG_Database__Password", Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheServerTakesItsCertificateAndKeyReadOnlyFromTheTlsServiceWithTheModeItDemands()
    {
        var database = ComposeEntries.Service(Lines, "database");

        Assert.Contains("database-tls:/etc/postgresql/tls:ro", ComposeEntries.Under(database, "volumes"));
        Assert.Contains("put /source/database/server.key 999:999 0600 /tls/server.key", Text, StringComparison.Ordinal);
        Assert.Equal([Tls + ":", Completed], ComposeEntries.Under(database, "depends_on"));
    }

    [Fact]
    public void TheCoreVerifiesTheServerAgainstTheAuthorityTheTlsServiceHandsIt()
    {
        Assert.Contains("put /source/database/root.crt 1654:1654 0644 /core/root.crt", Text, StringComparison.Ordinal);
        Assert.Contains("CDG_Database__RootCertificateFile: /custody/root.crt", Text, StringComparison.Ordinal);
        Assert.Contains("core-files:/custody:ro", ComposeEntries.Under(ComposeEntries.Service(Lines, "core"), "volumes"));
    }

    [Fact]
    public void TheCoreReadsTheLanguageServiceFolderBesideItsExecutableAndTheServerLogReadOnly()
    {
        var volumes = ComposeEntries.Under(ComposeEntries.Service(Lines, "core"), "volumes");

        Assert.Contains("language-service:/app/language-service:ro", volumes);
        Assert.Contains("database-log:/var/log/postgresql:ro", volumes);
        Assert.Contains("database-log:/var/log/postgresql", ComposeEntries.Under(ComposeEntries.Service(Lines, "database"), "volumes"));
    }

    [Fact]
    public void TheCoreStartsOnlyAfterTheSchemaAndTheServiceFolderAreThere()
    {
        var dependencies = ComposeEntries.Under(ComposeEntries.Service(Lines, "core"), "depends_on");

        Assert.Equal(["migrate:", Completed, "language-service:", Completed], dependencies);
    }

    [Fact]
    public void OnlyTheDatabaseAndTheCorePublishAPortAndOnlyOnLoopback()
    {
        var publishing = Services.Where(name => ComposeEntries.Service(Lines, name).Any(line => line.Trim() == "ports:")).ToList();

        Assert.Equal(["database", "core"], publishing);
        Assert.All(publishing.SelectMany(name => ComposeEntries.Under(ComposeEntries.Service(Lines, name), "ports")), port => Assert.StartsWith("127.0.0.1:", port, StringComparison.Ordinal));
    }

    /// <summary>
    /// The core reads every variable that starts with its prefix (<c>EnvironmentSource.Prefix</c>) and refuses the ones it
    /// does not declare, so a variable of the operator under that prefix would stop the core started from the same shell.
    /// </summary>
    [Fact]
    public void TheVariablesTheOperatorSetsStayOutsideTheCorePrefixAndTheExampleGivesEachOne()
    {
        var required = Interpolated().Matches(Text).Select(match => match.Groups[1].Value).Distinct().ToList();
        var given = Example.Select(line => line.Split('=', 2)[0]).ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(required);
        Assert.All(required, name => Assert.False(name.StartsWith("CDG_", StringComparison.OrdinalIgnoreCase), name));
        Assert.All(required, name => Assert.Contains(name, given));
    }

    [Fact]
    public void EveryPasswordOfTheExampleHasAtLeastFifteenCharacters()
    {
        var passwords = Example.Where(line => line.Split('=', 2)[0].EndsWith("_PASSWORD", StringComparison.Ordinal)).ToList();

        Assert.Equal(3, passwords.Count);
        Assert.All(passwords, line => Assert.True(line.Split('=', 2)[1].Length >= 15, line.Split('=', 2)[0]));
    }

    [Theory]
    [InlineData("core/Dockerfile")]
    [InlineData("language-service/Dockerfile")]
    public void TheImageFixesEveryBaseByDigestAndEndsAsAUserOtherThanRoot(string path)
    {
        var lines = DatabaseTool.ReadRepositoryLines(path);

        Assert.All(lines.Where(line => line.StartsWith("FROM ", StringComparison.Ordinal)), from => Assert.Matches(@"^FROM \S+:\S+@sha256:[0-9a-f]{64}( AS \w+)?$", from));
        Assert.DoesNotMatch(@"^USER (root|0)$", lines.Last(line => line.StartsWith("USER ", StringComparison.Ordinal)));
    }

    private static IEnumerable<string> Entries(IReadOnlyList<string> service, string key) =>
        service.Any(line => line.Trim() == key + ":") ? ComposeEntries.Under(service, key) : [];

    [GeneratedRegex(@"^    mem_limit: \d+[mg]$")]
    private static partial Regex MemoryLimit();

    [GeneratedRegex(@"^    cpus: ""?\d+(\.\d+)?""?$")]
    private static partial Regex ProcessorLimit();

    [GeneratedRegex(@"^    pids_limit: \d+$")]
    private static partial Regex ProcessLimit();

    [GeneratedRegex(@"\$\{(\w+):\?")]
    private static partial Regex Interpolated();

    // The key of a password or of the file that holds one; CDG_Passwords__WorkFactor names no password.
    [GeneratedRegex(@"^\w*password(_file)?:", RegexOptions.IgnoreCase)]
    private static partial Regex PasswordKey();
}
