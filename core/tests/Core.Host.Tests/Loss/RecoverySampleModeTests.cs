using Core.Boundary.Contracts;
using Core.Boundary.Fake;
using Core.Host.Loss;
using Core.Host.Submissions;
using Core.Host.Tests.Analysis;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Startup;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests.Loss;

/// <summary>
/// The submit-recovery-sample mode (issue 862) is asked for by the first argument alone, refuses before assembling the host when an identifier is missing, keeps the refusal of a host that was not
/// assembled, and says why the submission turned the sample back.
/// </summary>
[Trait("Category", "Database")]
public sealed class RecoverySampleModeTests
{
    [Theory]
    [InlineData("submit-recovery-sample", true)]
    [InlineData("submit-recovery-sample --domain 1", true)]
    [InlineData("--domain 1 submit-recovery-sample", false)]
    [InlineData("", false)]
    public void ModeIsAskedForByTheFirstArgumentAlone(string line, bool requested)
    {
        ArgumentNullException.ThrowIfNull(line);

        Assert.Equal(requested, RecoverySampleMode.Requested(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("--domain 1")]
    [InlineData("--person 1")]
    [InlineData("--domain 0 --person 1")]
    [InlineData("--domain 1 --person zqx")]
    [InlineData("--domain 1 --person 1 migrate")]
    public async Task IdentifierMissingOrNotANumberOrAnotherModeRefusesWithoutAssemblingTheHost(string identifiers)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var assembled = false;

        var launch = await RecoverySampleMode.RunAsync($"submit-recovery-sample {identifiers}".Split(' ', StringSplitOptions.RemoveEmptyEntries), Assemble, new KeyLossMode.Words(output, error));

        Assert.Equal((ExitCode.ConfigurationRefused, false, string.Empty), (await launch.RunAsync(), assembled, output.ToString()));
        Assert.Contains("--domain <id> --person <id>", error.ToString(), StringComparison.Ordinal);

        Task<HostLaunch> Assemble(string[] rest)
        {
            assembled = true;
            return Task.FromResult(HostLaunch.Ended(ExitCode.Success));
        }
    }

    [Fact]
    public async Task HostThatWasNotAssembledKeepsItsRefusalAndReceivesOnlyTheConfiguration()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        string[] received = [];

        var launch = await RecoverySampleMode.RunAsync(
            ["submit-recovery-sample", "--domain", "1", "--Database:Host=h", "--person=2"],
            rest =>
            {
                received = rest;
                return Task.FromResult(HostLaunch.Ended(ExitCode.StartupCheckFailed));
            },
            new KeyLossMode.Words(output, error));

        Assert.Equal(ExitCode.StartupCheckFailed, await launch.RunAsync());
        Assert.Equal(["--Database:Host=h"], received);
    }

    [Fact]
    public async Task RefusalOverAnAssembledHostIsTheExitOfTheProcessAndTheHostIsLetGo()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        await using var app = CompositionRoot.ClosedBuilder("http://127.0.0.1:0").Build();

        var launch = await RecoverySampleMode.RunAsync(
            ["submit-recovery-sample", "--domain", "1", "--person", "2"], _ => Task.FromResult(HostLaunch.Ready(app)), new KeyLossMode.Words(output, error));

        Assert.Equal(ExitCode.RecoveryRefused, await launch.RunAsync());
        _ = Assert.Throws<ObjectDisposedException>(() => app.Services.GetService<SubmissionServiceHolder>());
    }

    [Fact]
    public async Task HostWithNoDatabaseRefusesSayingWhatIsMissing()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await RecoverySampleMode.SubmitAsync(null, (1, 1), new KeyLossMode.Words(output, error));

        Assert.Equal((ExitCode.RecoveryRefused, string.Empty), (exit, output.ToString()));
        Assert.Contains("falta o banco ou a chave", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DatabaseThatDoesNotAnswerEndsWithItsOwnCode()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var holder = new SubmissionServiceHolder(1, _ => Task.FromException<SubmissionServiceHolder.Loaded?>(new NpgsqlException("zqx-detalhe")));

        var exit = await RecoverySampleMode.SubmitAsync(holder, (1, 1), new KeyLossMode.Words(output, error));

        Assert.Equal((ExitCode.RecoveryFailed, string.Empty), (exit, output.ToString()));
        Assert.Equal("submit-recovery-sample falhou ao falar com o banco; confira a conexão e repita", error.ToString().Trim());
    }

    [DatabaseFact]
    public async Task AnalysisThatIsUnavailableRefusesSayingItsCode()
    {
        await using var world = await SubmissionWorld.CreateAsync(gateOpen: false, recognizer: AnsweringRecognizer.Unavailable(UnavailabilityReason.TimedOut));
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await RecoverySampleMode.SubmitAsync(
            SubmissionServiceHolder.Of(world.Service, 1_000_000), (SubmissionWorld.Domain, 1), new KeyLossMode.Words(output, error));

        Assert.Equal((ExitCode.RecoveryRefused, string.Empty), (exit, output.ToString()));
        Assert.Contains("o envio respondeu analysis_unavailable", error.ToString(), StringComparison.Ordinal);
    }

    [DatabaseTheory]
    [InlineData(99, 1, "o domínio não existe")]
    [InlineData(1, 99, "a pessoa não existe")]
    public async Task DomainOrPersonNobodyKnowsRefusesNamingWhich(int domain, int person, string said)
    {
        await using var world = await SubmissionWorld.CreateAsync(gateOpen: false, recognizer: new FakeRecognizer());
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exit = await RecoverySampleMode.SubmitAsync(SubmissionServiceHolder.Of(world.Service, 1_000_000), (domain, person), new KeyLossMode.Words(output, error));

        Assert.Equal((ExitCode.RecoveryRefused, string.Empty), (exit, output.ToString()));
        Assert.Contains(said, error.ToString(), StringComparison.Ordinal);
    }
}
