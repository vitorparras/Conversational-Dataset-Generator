using System.Diagnostics;
using System.Globalization;

namespace Core.Tests.Architecture.CodeRules;

/// <summary>
/// A <c>dotnet</c> command run to its end under a time limit; past the limit, or on any failure to wait, the whole process tree is killed.
/// Only a few run at once in the test process, however many tests ask: each one brings an MSBuild and a compiler with it, and a
/// machine already busy with the other test projects cannot start that many. Each command leaves one line, on the error stream and in the
/// file ARCHITECTURE_DOTNET_LOG names, with how long it waited for its turn and how long it ran: a slow run says which command was slow.
/// </summary>
internal static class DotnetCommand
{
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    private const int AtOnce = 2;

    /// <summary>The exit code Windows gives a process that could not initialize (STATUS_DLL_INIT_FAILED), before its first line of code.</summary>
    private const int DllInitFailed = unchecked((int)0xC0000142);

    private static readonly SemaphoreSlim Running = new(AtOnce);

    private static readonly Lock Writing = new();

    public static Task<CommandOutcome> RunAsync(
        IReadOnlyList<string> arguments, string workingDirectory, CancellationToken cancellationToken, IReadOnlyDictionary<string, string>? environment = null) =>
        RunAsync(arguments, workingDirectory, environment, Record, cancellationToken);

    /// <summary>The run, with the line that says its wait and its run handed to <paramref name="record"/> at the end.</summary>
    internal static async Task<CommandOutcome> RunAsync(
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string>? environment,
        Action<string> record,
        CancellationToken cancellationToken)
    {
        var queued = Stopwatch.StartNew();
        await Running.WaitAsync(cancellationToken);
        var waited = queued.Elapsed;
        var running = Stopwatch.StartNew();
        var ended = false;
        try
        {
            var outcome = await RunToEndAsync(arguments, workingDirectory, environment ?? new Dictionary<string, string>(), cancellationToken);
            ended = true;
            return outcome;
        }
        finally
        {
            _ = Running.Release();
            RecordKeepingTheFailure(record, Line(arguments, workingDirectory, waited, running.Elapsed), ended);
        }
    }

    /// <summary>
    /// Hands the line to <paramref name="record"/>. When the command itself failed, a failure to write the line is dropped, so that the
    /// command's own exception is the one the test sees; when the command ended, a failure to write the line is thrown.
    /// </summary>
    private static void RecordKeepingTheFailure(Action<string> record, string line, bool ended)
    {
        try
        {
            record(line);
        }
        catch (IOException) when (!ended)
        {
            // The command's own exception is already on its way to the caller; the line is lost with it.
        }
        catch (UnauthorizedAccessException) when (!ended)
        {
            // As above: a log the run may not write to does not hide why the command failed.
        }
    }

    /// <summary>The command, the project or directory it ran on, its target if it names one, the wait for a turn and the run.</summary>
    internal static string Line(IReadOnlyList<string> arguments, string workingDirectory, TimeSpan waited, TimeSpan ran)
    {
        var subject = arguments.Skip(1).FirstOrDefault(argument => !argument.StartsWith('-')) ?? workingDirectory;
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(subject));
        var target = arguments.FirstOrDefault(argument => argument.StartsWith("-t:", StringComparison.Ordinal));
        var what = target is null ? $"{arguments[0]} {name}" : $"{arguments[0]} {name} {target}";
        return string.Create(CultureInfo.InvariantCulture, $"[dotnet] {what} wait={waited.TotalSeconds:F1}s run={ran.TotalSeconds:F1}s");
    }

    private static void Record(string line)
    {
        Console.Error.WriteLine(line);
        if (Environment.GetEnvironmentVariable("ARCHITECTURE_DOTNET_LOG") is { Length: > 0 } log)
        {
            lock (Writing)
            {
                File.AppendAllText(log, line + Environment.NewLine);
            }
        }
    }

    private static async Task<CommandOutcome> RunToEndAsync(
        IReadOnlyList<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string> environment, CancellationToken cancellationToken)
    {
        using var process = Process.Start(StartInfo(arguments, workingDirectory, environment)) ?? throw new InvalidOperationException("The command did not start.");
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Limit);
        try
        {
            await process.WaitForExitAsync(limit.Token);
            return NotInitialized(new CommandOutcome(process.ExitCode, await output, await error), arguments, workingDirectory);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"dotnet {arguments[0]} in {Path.GetFileName(workingDirectory)} did not end within {Limit}.");
        }
        finally
        {
            Kill(process);
        }
    }

    /// <summary>A command Windows could not initialize says so, instead of leaving its caller to read an empty output as a result.</summary>
    private static CommandOutcome NotInitialized(CommandOutcome outcome, IReadOnlyList<string> arguments, string workingDirectory) =>
        outcome.ExitCode == DllInitFailed
            ? throw new InvalidOperationException(
                $"dotnet {arguments[0]} in {Path.GetFileName(workingDirectory)} could not start: Windows ended it with 0xC0000142 (STATUS_DLL_INIT_FAILED) before its first line of code. " +
                "The machine ran out of resources to start a process; the build under test was never run.")
            : outcome;

    private static ProcessStartInfo StartInfo(IReadOnlyList<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string> environment)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment)
        {
            info.Environment[name] = value;
        }

        return info;
    }

    private static void Kill(Process process)
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }
    }
}
