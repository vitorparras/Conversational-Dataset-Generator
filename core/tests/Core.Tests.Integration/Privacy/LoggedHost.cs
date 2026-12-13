using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Host.Tests;
using Core.Host.Tests.Privacy;
using Core.Host.Tests.Supervision;
using Core.Persistence.People;
using Core.Tests.Integration.Hosts;

namespace Core.Tests.Integration.Privacy;

/// <summary>The built host, entered, with its log also in a file of its own, the moment the run began taken before it started, and a marker only this run seeds.</summary>
internal sealed partial class LoggedHost : IAsyncDisposable
{
    private const string Route = "/analysis";
    private const string SubmissionsRoute = "/lotes/novo";
    private const string SourceFormat = "cdg-conversa/1";
    private static readonly TimeSpan RefusalLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    private readonly SweepMarker beginning;
    private readonly AuthenticatedHost host;

    private LoggedHost(SweepMarker beginning, AuthenticatedHost host)
    {
        this.beginning = beginning;
        this.host = host;
    }

    public string Marker { get; } = LogMarker.Fresh();

    /// <summary>What the log file holds so far.</summary>
    public string LogText => host.LogText;

    /// <summary>The host with the fake recognizer, or with the real language service, which it starts; the real one fails the test when it cannot run.</summary>
    public static async Task<LoggedHost> StartAsync(bool realService, CancellationToken cancellationToken)
    {
        if (realService)
        {
            _ = RealServiceGuard.Require(LanguageServiceInterpreter.Available);
        }

        var beginning = new SweepMarker();
        try
        {
            var host = await AuthenticatedHost.StartAsync(new HostSetup { RealService = realService, WithLogFile = true, Function = PersonFunctions.Administration, Arguments = ["--Ingestion:ReviewSampleSize=1"] }, cancellationToken);
            return new LoggedHost(beginning, host);
        }
        catch
        {
            beginning.Dispose();
            throw;
        }
    }

    /// <summary>Asks the host to analyse the text, naming the analysis it resumes when there is one.</summary>
    public async Task<AnalysisReply> AskAsync(string text, string? resumes, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, string?> { ["text"] = text, ["language"] = "pt", ["resumes"] = resumes });
        using var response = await host.PostAsync(Route, body, cancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = document.RootElement;
        return new AnalysisReply(
            response.StatusCode,
            root.TryGetProperty("reference", out var reference) ? reference.GetString() : null,
            root.TryGetProperty("occurrences", out var occurrences) ? occurrences.GetInt32() : null);
    }

    /// <summary>Posts a body the route does not know and answers with the status.</summary>
    public async Task<HttpStatusCode> RejectedAsync(string text, CancellationToken cancellationToken)
    {
        using var response = await host.PostAsync(Route, JsonSerializer.Serialize(new { text, language = "pt", zqx = 1 }), cancellationToken);
        return response.StatusCode;
    }

    /// <summary>Kills the language service by the process number the host logged, from outside, and asks until the analysis is refused.</summary>
    public async Task<AnalysisReply> AskOnceTheServiceIsDeadAsync(CancellationToken cancellationToken)
    {
        using (var service = Process.GetProcessById(ServiceProcessId()))
        {
            service.Kill(entireProcessTree: true);
            await service.WaitForExitAsync(cancellationToken);
        }

        var deadline = DateTimeOffset.UtcNow + RefusalLimit;
        var reply = await AskAsync(Marker, resumes: null, cancellationToken);
        while (reply.Status != HttpStatusCode.ServiceUnavailable && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(PollInterval, cancellationToken);
            reply = await AskAsync(Marker, resumes: null, cancellationToken);
        }

        return reply;
    }

    /// <summary>Gives the person the function named, which the host reads again at the next request.</summary>
    public Task BecomeAsync(string function, CancellationToken cancellationToken) =>
        host.RunAsSuperuserAsync($"UPDATE public.person SET function_name = '{function}' WHERE name = '{host.Name}'", cancellationToken);

    /// <summary>Submits a conversation file to the domain given, as the form of the batch screen sends it, and says how the host answered.</summary>
    [SuppressMessage("Reliability", "CA2000", Justification = "The form takes the parts it is given and lets go of them with itself.")]
    public async Task<HttpStatusCode> SubmitAsync(string conversation, int domain, CancellationToken cancellationToken)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(domain.ToString(CultureInfo.InvariantCulture)), "domain" },
            { new StringContent("conversation"), "declaredForm" },
            { new StringContent(SourceFormat), "sourceFormat" },
            { new StringContent("true"), "originUnknown" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes(conversation)), "file", "conversa.json" },
        };
        using var response = await host.PostContentAsync(SubmissionsRoute, form, cancellationToken);
        return response.StatusCode;
    }

    /// <summary>Grants the person, in the function it holds, every domain, under a purpose of the test, as a grant is written.</summary>
    public Task GrantAsync(CancellationToken cancellationToken) =>
        host.RunAsSuperuserAsync(
            "INSERT INTO public.domain_grant (person_id, domain_id, expires_at, purpose, term_reference, function_name) "
            + $"SELECT p.id, d.id, now() + interval '30 days', 'zqx-finalidade: o fluxo', 'zqx-termo/1', p.function_name FROM public.person p CROSS JOIN public.domain d WHERE p.name = '{host.Name}'",
            cancellationToken);

    /// <summary>Presses a button of a screen, which posts an empty form with the session, and says how the host answered.</summary>
    public async Task<HttpStatusCode> PressAsync(string route, CancellationToken cancellationToken)
    {
        using var response = await host.PostFormAsAsync(route, new Dictionary<string, string>(), host.Identifier, cancellationToken);
        return response.StatusCode;
    }

    /// <summary>The record of access as the database keeps it: every event of the chain, each whole row as text followed by its step, reason and reference.</summary>
    public Task<string> AccessRecordAsync(CancellationToken cancellationToken) =>
        host.TextAsSuperuserAsync(
            "SELECT string_agg(e::text || ' ' || e.step || '|' || e.reason || '|' || coalesce(e.reference, ''), E'\\n' ORDER BY e.sequence) FROM public.custody_event e",
            cancellationToken);

    /// <summary>Reads a route with the session and says how the host answered.</summary>
    public async Task<HttpStatusCode> ReadAsync(string route, CancellationToken cancellationToken)
    {
        using var response = await host.GetAsync(route, cancellationToken);
        return response.StatusCode;
    }

    /// <summary>Ends the host and everything it started, and hands over what the run left to be read.</summary>
    public async Task<LogEvidence> StopAsync()
    {
        var (stdout, stderr) = await host.StopAsync();
        return new LogEvidence(Marker, stdout, stderr, host.LogFile, beginning.Since);
    }

    public async ValueTask DisposeAsync()
    {
        await host.DisposeAsync();
        beginning.Dispose();
    }

    [GeneratedRegex(@"Serviço de linguagem iniciado \(processo (\d+),")]
    private static partial Regex Started();

    private int ServiceProcessId() =>
        int.Parse(Started().Match(LogText).Groups[1].Value, CultureInfo.InvariantCulture);
}
