using System.Diagnostics;
using Core.Tests.Support.Harness;

namespace Core.Host.Tests.Privacy;

/// <summary>The host published into a folder of its own, the way the package step publishes it, from the sources of the working copy.</summary>
internal static class PublishedHost
{
    private const string Project = "core/src/Core.Host/Core.Host.csproj";
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Publishes into the folder and returns the full path of every file it wrote; a publish that fails fails with its cause and the end of what it said (PublishFailure),
    /// and one that outlasts the limit is killed and fails with the limit, how long it ran and the end of what it said.
    /// It builds in a tree of its own (obj and bin under an artifacts path in the temporary folder, restored in locked mode), so that nothing it writes is read or rewritten
    /// by the rest of the run, which uses the obj and bin of core/src at the same time; the tree outlives the process (PublishTree), so that only the first publish of a machine builds from nothing.
    /// </summary>
    public static async Task<IReadOnlyList<string>> IntoAsync(string folder, CancellationToken cancellationToken)
    {
        using var tree = await PublishTree.TakeAsync(RepositoryFiles.Root(), cancellationToken);
        var info = new ProcessStartInfo(RunningDotnet.Path)
        {
            WorkingDirectory = RepositoryFiles.Root(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        string[] arguments =
        [
            "publish", Project, "--artifacts-path", tree.Path, "-p:RestoreLockedMode=true", "--configuration", "Release",
            "--output", folder, "-nodeReuse:false", "-p:UseSharedCompilation=false",

            // The build of the CI already runs the analyzers over these sources; skipping them leaves the emitted files (generators still run) and spares the limit (#969).
            "-p:RunAnalyzers=false",
        ];
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        var clock = Stopwatch.StartNew();
        using var publish = Process.Start(info) ?? throw new InvalidOperationException("dotnet did not start.");
        var said = Task.WhenAll(publish.StandardOutput.ReadToEndAsync(cancellationToken), publish.StandardError.ReadToEndAsync(cancellationToken));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Limit);
        try
        {
            await publish.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            var elapsed = clock.Elapsed;
            Stop(publish);
            _ = await Task.WhenAny(said, Task.Delay(DrainTimeout, CancellationToken.None));
            var written = said.IsCompletedSuccessfully ? string.Join('\n', await said) : "its output did not close after it was killed";
            throw new TimeoutException(PublishFailure.TimedOut(Limit, elapsed, written, string.Empty));
        }
        finally
        {
            Stop(publish);
        }

        var streams = await said;
        return publish.ExitCode == 0
            ? [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)]
            : throw new InvalidOperationException(PublishFailure.Describe(publish.ExitCode, streams[0], streams[1]));
    }

    private static void Stop(Process publish)
    {
        if (!publish.HasExited)
        {
            publish.Kill(entireProcessTree: true);
        }
    }
}
