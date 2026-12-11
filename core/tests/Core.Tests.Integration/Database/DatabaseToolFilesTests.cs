using Core.Persistence.Tests.Fixtures;

namespace Core.Tests.Integration.Database;

/// <summary>What tools/database promises in its files, checked without Docker.</summary>
public sealed class DatabaseToolFilesTests
{
    [Fact]
    public void DockerfilePinsTheBaseImageByTagAndDigest()
    {
        var lines = DatabaseTool.ReadLines("Dockerfile");

        var from = Assert.Single(lines, line => line.StartsWith("FROM ", StringComparison.Ordinal));

        Assert.Matches(@"^FROM postgres:17\.\d+-bookworm@sha256:[0-9a-f]{64}$", from);
    }

    [Fact]
    public void DockerfileInstallsThePgauditPackageOfTheServerMajorWithoutAVersionTheRepositoryCanDrop()
    {
        var dockerfile = DatabaseTool.ReadText("Dockerfile");

        Assert.Contains("install -y --no-install-recommends postgresql-17-pgaudit;", dockerfile, StringComparison.Ordinal);
        Assert.DoesNotContain("postgresql-17-pgaudit=", dockerfile, StringComparison.Ordinal);
    }

    [Fact]
    public void DockerfilePrintsTheVersionOfPgauditThatTheBuildInstalled()
    {
        var dockerfile = DatabaseTool.ReadText("Dockerfile");

        Assert.Matches(@"dpkg-query -W -f='[^']*\$\{Version\}[^']*' postgresql-17-pgaudit", dockerfile);
    }

    [Fact]
    public void DockerfileSetsTheAuditToReadAndWriteWithoutParametersOrErrorDetail()
    {
        var dockerfile = DatabaseTool.ReadText("Dockerfile");

        Assert.Contains("\"pgaudit.log = 'read, write'\"", dockerfile, StringComparison.Ordinal);
        Assert.Contains("\"pgaudit.log_parameter = off\"", dockerfile, StringComparison.Ordinal);
        Assert.Contains("\"log_parameter_max_length = 0\"", dockerfile, StringComparison.Ordinal);
        Assert.Contains("\"log_parameter_max_length_on_error = 0\"", dockerfile, StringComparison.Ordinal);
        Assert.Contains("\"log_min_messages = log\"", dockerfile, StringComparison.Ordinal);
    }

    [Fact]
    public void DockerfileWritesTheServerLogAsCsvlogOutsideTheDataDirectory()
    {
        var dockerfile = DatabaseTool.ReadText("Dockerfile");

        Assert.Contains("\"log_destination = 'csvlog'\"", dockerfile, StringComparison.Ordinal);
        Assert.Contains("\"log_directory = '/var/log/postgresql'\"", dockerfile, StringComparison.Ordinal);
        Assert.Contains("\"log_truncate_on_rotation = off\"", dockerfile, StringComparison.Ordinal);
    }

    [Fact]
    public void DockerfileServesTlsWithTheCertificateAndKeyMountedForTheServer()
    {
        var dockerfile = DatabaseTool.ReadText("Dockerfile");

        Assert.Contains("\"ssl = on\"", dockerfile, StringComparison.Ordinal);
        Assert.Contains("\"ssl_cert_file = '/etc/postgresql/tls/server.crt'\"", dockerfile, StringComparison.Ordinal);
        Assert.Contains("\"ssl_key_file = '/etc/postgresql/tls/server.key'\"", dockerfile, StringComparison.Ordinal);
    }

    [Fact]
    public void InitScriptTurnsEveryHostLineIntoHostssl()
    {
        var script = DatabaseTool.ReadText("init/01-database.sh");

        Assert.Contains("sed -i -E 's/^host([[:space:]])/hostssl\\1/' \"$PGDATA/pg_hba.conf\"", script, StringComparison.Ordinal);
    }

    [Fact]
    public void InitScriptCreatesTheOwnerAndTheApplicationRoles()
    {
        var script = DatabaseTool.ReadText("init/01-database.sh");

        Assert.Contains("CREATE ROLE owner ", script, StringComparison.Ordinal);
        Assert.Contains("CREATE ROLE app ", script, StringComparison.Ordinal);
    }

    [Fact]
    public void InitScriptTakesEveryPasswordFromAPsqlVariable()
    {
        var script = DatabaseTool.ReadText("init/01-database.sh");

        Assert.DoesNotMatch(@"(?i)\bPASSWORD\s+(?!:')", script);
    }

    /// <summary>The compose hands every password over as a file under /run/secrets (issue 1111); the tests hand it in the environment.</summary>
    [Theory]
    [InlineData("DATABASE_OWNER_PASSWORD")]
    [InlineData("DATABASE_APP_PASSWORD")]
    public void InitScriptReadsTheRolePasswordFromTheFileTheVariableNamesWhenOneIsGiven(string variable)
    {
        var script = DatabaseTool.ReadText("init/01-database.sh");

        Assert.Contains($"if [ -n \"${{{variable}_FILE:-}}\" ]; then {variable}=\"$(cat \"${variable}_FILE\")\"; fi", script, StringComparison.Ordinal);
        Assert.True(
            script.IndexOf($"{variable}_FILE", StringComparison.Ordinal) < script.IndexOf($": \"${{{variable}:?", StringComparison.Ordinal),
            "o arquivo é lido antes da conferência de que a senha existe");
        Assert.Matches($@"(?m)^export (\w+ )*{variable}( \w+)*$", script);
        Assert.True(
            script.IndexOf("\nexport ", StringComparison.Ordinal) < script.IndexOf("\n\\getenv ", StringComparison.Ordinal),
            "o psql lê a senha do ambiente com \\getenv, que só vê a variável exportada");
    }
}
