using System.ComponentModel;

namespace Core.Tests.Architecture.CodeRules;

/// <summary>
/// The line each <c>dotnet</c> command leaves in the log of the step test_build_canaries: what ran, how long it waited for its turn and how
/// long it ran. tools/verify-code/tests/test_test_architecture.py reads the same lines.
/// </summary>
public sealed class DotnetCommandLineTests
{
    [Fact]
    public void LineSaysTheCommandTheProjectTheTargetTheWaitAndTheRun()
    {
        var project = Path.Combine("fixtures", "App", "App.csproj");

        var line = DotnetCommand.Line(["msbuild", project, "-nologo", "-t:Compile"], "fixtures", TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(2));

        Assert.Equal("[dotnet] msbuild App.csproj -t:Compile wait=1.5s run=2.0s", line);
    }

    [Fact]
    public void LineOfACommandWithoutProjectNamesItsDirectory()
    {
        var line = DotnetCommand.Line(["--version"], Path.Combine("temp", "scratch"), TimeSpan.Zero, TimeSpan.FromSeconds(0.5));

        Assert.Equal("[dotnet] --version scratch wait=0.0s run=0.5s", line);
    }

    [Fact]
    public async Task EachCommandRunLeavesItsOneLineWhenItEnds()
    {
        using var scratch = ScratchDirectory.Create();
        var recorded = new List<string>();

        var outcome = await DotnetCommand.RunAsync(["--version"], scratch.Path, null, recorded.Add, TestContext.Current.CancellationToken);

        Assert.Equal(0, outcome.ExitCode);
        var line = Assert.Single(recorded);
        Assert.Matches($@"^\[dotnet\] --version {Path.GetFileName(scratch.Path)} wait=[0-9]+\.[0-9]s run=[0-9]+\.[0-9]s$", line);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALineThatCannotBeWrittenLeavesTheFailureOfTheCommandToItsCaller(bool denied)
    {
        var missing = Path.Combine(Path.GetTempPath(), $"zqx-marker-4471-{Guid.NewGuid():N}");
        var recorded = new List<string>();
        Exception refusal = denied ? new UnauthorizedAccessException("the log is not writable") : new IOException("the log is full");
        void Refuse(string line)
        {
            recorded.Add(line);
            throw refusal;
        }

        _ = await Assert.ThrowsAsync<Win32Exception>(() => DotnetCommand.RunAsync(["--version"], missing, null, Refuse, TestContext.Current.CancellationToken));

        _ = Assert.Single(recorded);
    }

    [Fact]
    public async Task ALineThatCannotBeWrittenAfterTheCommandEndedFailsTheRun()
    {
        using var scratch = ScratchDirectory.Create();

        var refused = await Assert.ThrowsAsync<IOException>(() => DotnetCommand.RunAsync(
            ["--version"], scratch.Path, null, _ => throw new IOException("the log is full"), TestContext.Current.CancellationToken));

        Assert.Equal("the log is full", refused.Message);
    }
}
