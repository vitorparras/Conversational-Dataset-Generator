using Core.Host.Domains;
using Core.Host.Operators;
using Core.Persistence.Custody;
using Core.Platform.Startup;
using Core.Tests.Support.Net;
using Npgsql;

namespace Core.Host.Tests.Custody;

/// <summary>
/// The declare-custodian mode (#1261) is asked for by the first argument alone, takes the guard and the number of the person once each, refuses without touching the database when
/// either does not hold or the owner credential is missing, loads the configuration of the migration, which needs no key of the serving mode, fails with a code of its own when the
/// database does not answer, and never prints the credential.
/// </summary>
public sealed class HolderModeTests
{
    private const string NeverPrinted = "ZQX-never-printed-7731";

    [Theory]
    [InlineData("declare-custodian --role key --person 7", true)]
    [InlineData("declare-custodian", true)]
    [InlineData("--role key declare-custodian", false)]
    [InlineData("grant-domain --person zqx-pessoa", false)]
    public void ModeIsAskedForByTheFirstArgumentAlone(string line, bool requested)
    {
        ArgumentNullException.ThrowIfNull(line);

        Assert.Equal(requested, HolderMode.Requested(Words(line)));
    }

    [Theory]
    [InlineData("declare-custodian --person 7")]
    [InlineData("declare-custodian --role key")]
    [InlineData("declare-custodian --role chave --person 7")]
    [InlineData("declare-custodian --role Key --person 7")]
    [InlineData("declare-custodian --role key --person zqx-pessoa")]
    [InlineData("declare-custodian --role key --person 0")]
    [InlineData("declare-custodian --role key --person -3")]
    [InlineData("declare-custodian --role key --role database --person 7")]
    [InlineData("declare-custodian --role key --person 7 --person 8")]
    public async Task AnOptionMissingRepeatedOrOutOfShapeRefusesBeforeTheDatabase(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        using var output = new StringWriter();
        using var error = new StringWriter();

        var launch = await HolderMode.RunAsync(Words(line), output, error);

        Assert.Equal((ExitCode.ConfigurationRefused, string.Empty), (await launch.RunAsync(), output.ToString()));
        Assert.Contains("recusado: informe --role key ou --role database e --person com o número da pessoa, uma vez cada", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeclareCommandWithoutOwnerCredentialExitsWith78()
    {
        var built = HostInstallation.Built(HostProcess.FreeAddress());
        var installation = built with { Arguments = ["declare-custodian", "--role", "database", "--person", "7", .. built.Arguments], ProvidesDatabase = false };

        var exit = await HostProcess.RunToExitAsync(installation, HostProcess.StartupTimeout, TestContext.Current.CancellationToken);

        Assert.Equal((int)ExitCode.ConfigurationRefused, exit.Code);
        Assert.Contains("'Database:Password'", exit.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CommandLoadsTheConfigurationOfTheMigrationAndNeedsNoKeyOfTheServingMode()
    {
        using var closed = new ClosedPort();
        var built = HostInstallation.Built(HostProcess.FreeAddress());
        var installation = built with
        {
            Arguments = ["declare-custodian", "--role", "key", "--person", "7", .. built.Arguments],
            ProvidesDatabase = false,
            Environment = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["CDG_Database__Host"] = $"127.0.0.1:{closed.Number}",
                ["CDG_Database__Name"] = "zqx_database",
                ["CDG_Database__Username"] = "zqx_owner",
                ["CDG_Database__Password"] = NeverPrinted,
            },
            DeclaresInstallation = false,
            DeclaresWorkFactor = false,
            DeclaresVerificationInterval = false,
            DeclaresInstallationId = false,
            DeclaresIngestionConditions = false,
            DeclaresSmallSliceLimits = false,
            DeclaresTaxonomyFolder = false,
            DeclaresSeal = false,
        };

        var exit = await HostProcess.RunToExitAsync(installation, HostProcess.StartupTimeout, TestContext.Current.CancellationToken);

        Assert.Equal((int)ExitCode.CustodianFailed, exit.Code);
        Assert.Contains("nada foi gravado", exit.Error, StringComparison.Ordinal);
        Assert.DoesNotContain(new[] { "Installation:", "Custody:", "Ingestion:", "Metrics:", "Taxonomy:", NeverPrinted }, key => exit.Error.Contains(key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task DatabaseThatCannotBeReachedFailsWithItsOwnCodeAndNeverPrintsTheCredential()
    {
        var unreachable = new NpgsqlConnectionStringBuilder { Host = "127.0.0.1", Port = 1, Username = "u", Password = NeverPrinted, Database = "d", Timeout = 2, Pooling = false };
        await using var dataSource = NpgsqlDataSource.Create(unreachable);
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await HolderMode.WriteAsync(dataSource, new HolderMode.Request(CustodianRole.Key, 7), new DomainGenerationMode.Words(output, error));

        Assert.Equal((ExitCode.CustodianFailed, string.Empty), (exit, output.ToString()));
        Assert.Contains("nada foi gravado", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(NeverPrinted, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheExitCodesOfTheDeclarationAreFortySixAndFortySevenAndDistinctFromTheOthers() =>
        Assert.Equal(
            (46, 47, Enum.GetValues<ExitCode>().Length),
            ((int)ExitCode.CustodianRefused, (int)ExitCode.CustodianFailed, Enum.GetValues<ExitCode>().Select(code => (int)code).Distinct().Count()));

    private static string[] Words(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
