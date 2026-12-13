using Core.Host.Domains;
using Core.Persistence.Domains;
using Core.Platform.Startup;
using Npgsql;

namespace Core.Host.Tests.Domains;

/// <summary>
/// The grant-domain and revoke-domain-grant modes (#1091) are asked for by the first argument alone, take each option once, the day as AAAA-MM-DD and, to grant, the function,
/// the purpose and the term, refuse without touching the database when an option does not hold, fail with a code of their own when the database does not answer, and never print the credential.
/// </summary>
public sealed class DomainGrantModeTests
{
    private const string Unreachable = "Host=127.0.0.1;Port=1;Username=u;Password=ZQX-never-printed-7731;Database=d;Timeout=2;Pooling=false";

    [Theory]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --domain zqx-dominio --until 2099-01-01 --purpose zqx-finalidade --term zqx-termo-1", true)]
    [InlineData("revoke-domain-grant --person zqx-pessoa --domain zqx-dominio", true)]
    [InlineData("grant-domain", true)]
    [InlineData("revoke-domain-label --label texto-bruto/1/v1", false)]
    [InlineData("--person zqx-pessoa grant-domain", false)]
    [InlineData("", false)]
    public void ModeIsAskedForByTheFirstArgumentAlone(string line, bool requested)
    {
        ArgumentNullException.ThrowIfNull(line);

        Assert.Equal(requested, DomainGrantMode.Requested(Words(line)));
    }

    [Theory]
    [InlineData("grant-domain --function Anotação --domain zqx-dominio --until 2099-01-01 --purpose zqx-finalidade --term zqx-termo-1")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --until 2099-01-01 --purpose zqx-finalidade --term zqx-termo-1")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --domain zqx-dominio --purpose zqx-finalidade --term zqx-termo-1")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --person zqx-outra --domain zqx-dominio --until 2099-01-01 --purpose zqx-finalidade --term zqx-termo-1")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --domain zqx-dominio --until 31/12/2099 --purpose zqx-finalidade --term zqx-termo-1")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --domain zqx-dominio --until 2099-02-30 --purpose zqx-finalidade --term zqx-termo-1")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --domain zqx-dominio --until=2099-1-1 --purpose zqx-finalidade --term zqx-termo-1")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --domain zqx-dominio --until 2099-01-01 --term zqx-termo-1")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --domain zqx-dominio --until 2099-01-01 --purpose zqx-finalidade")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --domain zqx-dominio --until 2099-01-01 --purpose zqx-finalidade --term zqx-termo-1 --term zqx-termo-2")]
    [InlineData("grant-domain --function Anotação --person zqx-pessoa --domain zqx-dominio --until 2099-01-01 --purpose zqx-finalidade --purpose zqx-outra --term zqx-termo-1")]
    [InlineData("revoke-domain-grant --domain zqx-dominio")]
    [InlineData("revoke-domain-grant --person zqx-pessoa --domain zqx-dominio --domain zqx-outro")]
    public Task AnOptionMissingOrRepeatedOrADayInAnotherFormRefusesBeforeTheDatabase(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return RefusedBeforeTheDatabaseAsync(line);
    }

    [Theory]
    [InlineData("grant-domain --person zqx-pessoa --domain zqx-dominio --until 2099-01-01 --purpose zqx-finalidade --term zqx-termo-1")]
    [InlineData("grant-domain --function Anotação --function Avaliação --person zqx-pessoa --domain zqx-dominio --until 2099-01-01 --purpose zqx-finalidade --term zqx-termo-1")]
    public async Task GrantCommandWithoutFunctionExitsWith78(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        using var output = new StringWriter();
        using var error = new StringWriter();

        var launch = await DomainGrantMode.RunAsync(Words(line), output, error);

        Assert.Equal((78, string.Empty), ((int)await launch.RunAsync(), output.ToString()));
        Assert.Contains("--function", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("grant-domain")]
    [InlineData("revoke-domain-grant")]
    public async Task DatabaseThatCannotBeReachedFailsWithItsOwnCodeAndNeverPrintsTheCredential(string word)
    {
        await using var dataSource = NpgsqlDataSource.Create(Unreachable);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var terms = word == "grant-domain" ? new DomainGrantTerms(new DateOnly(2099, 1, 1), "zqx-finalidade", "zqx-termo-1", "Anotação") : null;
        var request = new DomainGrantMode.Request(word, "zqx-pessoa", "zqx-dominio", terms);

        var exit = await DomainGrantMode.WriteAsync(dataSource, request, new DomainGenerationMode.Words(output, error));

        Assert.Equal((ExitCode.DomainGrantFailed, string.Empty), (exit, output.ToString()));
        Assert.Contains("nada foi gravado", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("ZQX-never-printed-7731", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(" ", "zqx-termo-1")]
    [InlineData("zqx-finalidade", "zqx termo")]
    public async Task TermsOutOfShapeAreRefusedBeforeTheDatabaseWithTheGrantCodeAndNeverEchoThePurpose(string purpose, string term)
    {
        await using var dataSource = NpgsqlDataSource.Create(Unreachable);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var request = new DomainGrantMode.Request("grant-domain", "zqx-pessoa", "zqx-dominio", new DomainGrantTerms(new DateOnly(2099, 1, 1), purpose, term, "Anotação"));

        var exit = await DomainGrantMode.WriteAsync(dataSource, request, new DomainGenerationMode.Words(output, error));

        Assert.Equal((ExitCode.DomainGrantRefused, string.Empty), (exit, output.ToString()));
        Assert.Contains("--purpose não pode ficar em branco", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("zqx-finalidade", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheExitCodesOfTheGrantAreFortyFourAndFortyFiveAndDistinctFromTheOthers() =>
        Assert.Equal(
            (44, 45, Enum.GetValues<ExitCode>().Length),
            ((int)ExitCode.DomainGrantRefused, (int)ExitCode.DomainGrantFailed, Enum.GetValues<ExitCode>().Select(code => (int)code).Distinct().Count()));

    private static async Task RefusedBeforeTheDatabaseAsync(string line)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var launch = await DomainGrantMode.RunAsync(Words(line), output, error);

        Assert.Equal((ExitCode.ConfigurationRefused, string.Empty), (await launch.RunAsync(), output.ToString()));
        Assert.Contains("recusado: informe --person e --domain uma vez", error.ToString(), StringComparison.Ordinal);
    }

    private static string[] Words(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
