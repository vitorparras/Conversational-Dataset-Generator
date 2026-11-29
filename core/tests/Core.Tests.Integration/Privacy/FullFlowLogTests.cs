using System.Net;
using Core.Host.Tests.Privacy;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Tests.Integration.Privacy;

/// <summary>
/// The logs of the two processes carry nothing of the material seeded across what the real host takes today (issue #107, CA-1, first part): the text a person has analysed by the real
/// language service, the conversation file the host reads and turns back for a domain it grants no one, and the batch screens. The submission written to the end is swept through the
/// host's log pipeline in <c>Core.Host.Tests</c>, since the host grants no domain yet. Each value is swept in the console, the error stream both processes share, the log file and any
/// file the run wrote; the test also shows that both processes logged the run, so a sweep over nothing cannot pass.
/// </summary>
[Trait("Category", "Database")]
public sealed class FullFlowLogTests
{
    private static readonly string[] Reads = ["/lotes", "/lotes/novo", "/lotes/1", "/lotes/1/revisao", "/ingestion/batches", "/ingestion/batches/1"];

    [Trait("Category", "RealService")]
    [DatabaseFact]
    public async Task FullFlowLogsOfBothProcessesCarryNoSeededValue()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await LoggedHost.StartAsync(realService: true, cancellationToken);
        var (person, sender, quoted) = (host.Marker, LogMarker.Fresh(), LogMarker.Fresh());

        var reply = await host.AskAsync($"falei com {person} ontem", resumes: null, cancellationToken);
        await host.BecomeAsync(PersonFunctions.Curation, cancellationToken);
        var submitted = await host.SubmitAsync(Conversation(sender, $"o arquivo cita {quoted} e {person}"), domain: 1, cancellationToken);
        List<HttpStatusCode> read = [];
        foreach (var route in Reads)
        {
            read.Add(await host.ReadAsync(route, cancellationToken));
        }

        var evidence = await host.StopAsync();

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (reply.Status, submitted));
        Assert.DoesNotContain(read, status => (int)status >= 500);
        Assert.Contains("Pedido analisado pelo serviço de linguagem", host.LogText, StringComparison.Ordinal);
        Assert.Contains("\"event\": \"analyzed\"", evidence.Stderr, StringComparison.Ordinal);
        Assert.Empty(new[] { person, sender, quoted }.SelectMany(seeded => LogSweep.Leaks(evidence with { Marker = seeded })));
    }

    /// <summary>A conversation of the format with one message; the values are markers, which need no escaping in JSON.</summary>
    private static string Conversation(string sender, string text) =>
        $$"""{"formato":"cdg-conversa/1","mensagens":[{"id":"m0","remetente":"{{sender}}","instante":"2031-03-04T08:00:00Z","texto":"{{text}}"}]}""";
}
