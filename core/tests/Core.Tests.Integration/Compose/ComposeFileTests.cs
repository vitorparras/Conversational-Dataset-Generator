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

    private static IEnumerable<string> Puts => Lines.Select(line => line.Trim()).Where(line => line.StartsWith("put /", StringComparison.Ordinal));

    [Fact]
    public void ComposeRunsTheDatabaseTheLanguageServiceFolderAndTheCore()
    {
        Assert.Equal([Tls, "database", "language-service", "migrate", "core"], Services);
    }

    /// <summary>A named volume missing from the top of the file makes the whole project invalid, before any container starts.</summary>
    [Fact]
    public void EveryNamedVolumeAServiceMountsIsDeclared()
    {
        var declared = ComposeEntries.Names(Lines, "volumes");
        var named = Services
            .SelectMany(name => Entries(ComposeEntries.Service(Lines, name), "volumes"))
            .Select(volume => volume.Split(':')[0])
            .Where(source => !source.StartsWith('.') && !source.StartsWith('/') && !source.StartsWith('$'))
            .ToList();

        Assert.Contains("language-service", named);
        Assert.All(named, source => Assert.Contains(source, declared));
    }

    /// <summary>The services that only copy files need no network, and the tls one runs as root.</summary>
    [Theory]
    [InlineData(Tls)]
    [InlineData("language-service")]
    public void TheServicesThatOnlyCopyFilesHaveNoNetwork(string name)
    {
        Assert.Contains("network_mode: none", ComposeEntries.Service(Lines, name).Select(line => line.Trim()));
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

    /// <summary>Outside Swarm a secret of the compose is bound with the owner and mode it has on the host, unreadable by the
    /// server and the core at 0600, so the tls service hands each password over instead, and no container takes one in its
    /// environment.</summary>
    [Fact]
    public void NoPasswordTravelsAsASecretOfTheComposeNorInAnEnvironment()
    {
        var environments = Services.SelectMany(name => Entries(ComposeEntries.Service(Lines, name), "environment"));

        Assert.DoesNotContain("secrets:", Lines);
        Assert.DoesNotContain(Services, name => ComposeEntries.Service(Lines, name).Any(line => line.Trim() == "secrets:"));
        Assert.Equal(
            ["POSTGRES_PASSWORD_FILE: /run/secrets/postgres_password", "DATABASE_OWNER_PASSWORD_FILE: /run/secrets/owner_password", "DATABASE_APP_PASSWORD_FILE: /run/secrets/app_password"],
            environments.Where(entry => PasswordKey().IsMatch(entry)));
        Assert.DoesNotContain("CDG_Database__Password", Text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The server creates the roles of the owner and of the application with their passwords, the migration connects as
    /// the owner and the core as the application, so each reader gets only what it reads, at 0400 and on a volume of its own.</summary>
    [Fact]
    public void EachReaderReceivesOnlyItsOwnPasswordOnAVolumeOfItsOwn()
    {
        var mounted = Services.ToDictionary(
            name => name,
            name => Entries(ComposeEntries.Service(Lines, name), "volumes").Where(volume => volume.Contains("secrets", StringComparison.Ordinal)).ToList());

        Assert.Equal(
            [
                "put /source/secrets/postgres_password 999:999 0400 /secrets/database/postgres_password",
                "put /source/secrets/owner_password 999:999 0400 /secrets/database/owner_password",
                "put /source/secrets/app_password 999:999 0400 /secrets/database/app_password",
                "put /source/secrets/owner_password 1654:1654 0400 /secrets/migrate/database_password",
                "put /source/secrets/app_password 1654:1654 0400 /secrets/core/database_password",
            ],
            Puts.Where(line => line.StartsWith("put /source/secrets/", StringComparison.Ordinal)));
        Assert.Equal(["database-secrets:/run/secrets:ro"], mounted["database"]);
        Assert.Equal(["migrate-secrets:/run/secrets:ro"], mounted["migrate"]);
        Assert.Equal(["core-secrets:/run/secrets:ro"], mounted["core"]);
        Assert.Empty(mounted["language-service"]);
    }

    [Fact]
    public void TheTlsServiceHandsEveryFileOfTheOperatorWithTheOwnerAndTheModeItsReaderDemands()
    {
        Assert.Equal(
            [
                "put /source/database/server.crt 999:999 0644 /tls/server.crt",
                "put /source/database/server.key 999:999 0600 /tls/server.key",
                "put /source/database/root.crt 1654:1654 0644 /core/root.crt",
                "put /source/core/tls.crt 1654:1654 0644 /core/tls.crt",
                "put /source/core/tls.key 1654:1654 0600 /core/tls.key",
                "put /source/core/chave 1654:1654 0600 /core/chave",
                "put /source/core/rotulos 1654:1654 0600 /core/rotulos",
                "put /source/core/epocas 1654:1654 0600 /core/epocas",
                "put /source/database/root.crt 1654:1654 0644 /secrets/migrate/root.crt",
            ],
            Puts.Where(line => !line.StartsWith("put /source/secrets/", StringComparison.Ordinal)));
        Assert.Contains("put() { rm -f \"$$4\"; cp \"$$1\" \"$$4\"; chmod \"$$3\" \"$$4\"; chown \"$$2\" \"$$4\"; }", Lines.Select(line => line.Trim()));
    }

    /// <summary>The migration connects as the owner and checks the server against the authority; the key of the custody is not its.</summary>
    [Fact]
    public void TheMigrationReadsOnlyTheAuthorityAndItsPassword()
    {
        var migrate = ComposeEntries.Service(Lines, "migrate");

        Assert.Equal(["migrate-secrets:/run/secrets:ro"], Entries(migrate, "volumes"));
        Assert.Contains("CDG_Database__RootCertificateFile: /run/secrets/root.crt", migrate.Select(line => line.Trim()));
    }

    /// <summary>The tls, language-service and migrate services copy or apply and end; a restart policy would run them again.</summary>
    [Fact]
    public void NoServiceRestartsSoTheOneShotServicesEnd()
    {
        Assert.DoesNotContain(Lines, line => line.TrimStart().StartsWith("restart:", StringComparison.Ordinal));
    }

    /// <summary>The core reads the password from the file of its volume, so it never sits in the environment of the process.</summary>
    [Fact]
    public void TheCoreTakesItsPasswordFromTheFileOfItsVolume()
    {
        var entrypoint = DatabaseTool.ReadRepositoryLines("core/entrypoint.sh");

        Assert.Contains("export CDG_Database__PasswordFile=/run/secrets/database_password", entrypoint);
        Assert.DoesNotContain(entrypoint, line => line.Contains("CDG_Database__Password=", StringComparison.Ordinal));
        Assert.DoesNotContain(entrypoint, line => line.Contains("cat /run/secrets", StringComparison.Ordinal));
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

    /// <summary>Without a size the draw of the sample is refused (issue 1027), so a batch of the compose never reaches its review.</summary>
    [Fact]
    public void TheCoreTakesTheSizeOfTheReviewSampleFromTheOperator()
    {
        var environment = ComposeEntries.Under(ComposeEntries.Service(Lines, "core"), "environment");

        Assert.Contains(environment, entry => entry.StartsWith("CDG_Ingestion__ReviewSampleSize: ${INGESTION_REVIEW_SAMPLE_SIZE:?", StringComparison.Ordinal));
        Assert.Contains(Example, line => Regex.IsMatch(line, @"^INGESTION_REVIEW_SAMPLE_SIZE=[1-9]\d*$"));
    }

    /// <summary>The compose has no condition on the kind, and the core refuses an empty value, so the declaration a real installation demands is required of every one.</summary>
    [Theory]
    [InlineData("CDG_Custody__LastRecoveryTest: ${CUSTODY_LAST_RECOVERY_TEST:?")]
    [InlineData("CDG_Custody__Holder: ${CUSTODY_HOLDER:?")]
    public void TheCoreTakesTheDeclarationOfTheSafekeepingCopyFromTheOperator(string entry)
    {
        var environment = ComposeEntries.Under(ComposeEntries.Service(Lines, "core"), "environment");

        Assert.Contains(environment, line => line.StartsWith(entry, StringComparison.Ordinal));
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
    public void TheExampleNamesTheFolderOfThePasswordsAndCarriesNone()
    {
        Assert.Contains(Example, line => line.StartsWith("SECRETS_DIR=", StringComparison.Ordinal));
        Assert.DoesNotContain(Example, line => !line.StartsWith('#') && line.Split('=', 2)[0].EndsWith("PASSWORD", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Sixteen random bytes in hexadecimal are 32 characters, over the floor of 15, closed to others.</summary>
    [Fact]
    public void TheToolMakesEachPasswordOfMoreThanFifteenCharactersClosedToOthers()
    {
        var script = DatabaseTool.ReadRepositoryLines("tools/database/new_secrets.sh").ToList();

        Assert.Contains("umask 077", script);
        Assert.True(
            script.IndexOf("umask 077") < script.FindIndex(line => line.Contains("openssl rand", StringComparison.Ordinal)),
            "a máscara só fecha o arquivo que vem depois dela");
        Assert.True(
            script.IndexOf("umask 077") < script.FindIndex(line => line.StartsWith("mkdir", StringComparison.Ordinal)),
            "a pasta nasce fechada, para que os nomes dos arquivos não fiquem listáveis");
        Assert.Contains("for name in postgres_password owner_password app_password; do", script);
        Assert.Contains(script, line => line.StartsWith("  [ -e \"$folder/$name\" ] || openssl rand -hex 16 ", StringComparison.Ordinal));
    }

    /// <summary>The openssl of Windows ends its line with a carriage return, which the server would take into the password of the role.</summary>
    [Fact]
    public void TheToolWritesEachPasswordWithoutACarriageReturn()
    {
        var script = DatabaseTool.ReadRepositoryLines("tools/database/new_secrets.sh");

        Assert.Contains("  [ -e \"$folder/$name\" ] || openssl rand -hex 16 | tr -d '\\r' > \"$folder/$name\"", script);
    }

    [Fact]
    public void TheCoreImageBuildsUnderTheAnalyzerRulesOfTheRepository()
    {
        Assert.Contains("COPY global.json .editorconfig ./", DatabaseTool.ReadRepositoryLines("core/Dockerfile"));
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
