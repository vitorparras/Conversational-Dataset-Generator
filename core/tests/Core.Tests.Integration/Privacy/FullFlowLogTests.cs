using System.Net;
using Core.Host.Tests.Privacy;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;

namespace Core.Tests.Integration.Privacy;

/// <summary>
/// The logs of the two processes and the record of access carry nothing of the material seeded across the full flow of the real host (issue #107, CA-1, first part; issue #117, CA-4):
/// the text a person has analysed by the real language service, then, under a grant of the domain, the conversation submitted, drawn, reviewed and approved, and its item read in the
/// stock, facts and pseudonymized text. Each value is swept in the console, the error stream both processes share, the log file, any file the run wrote and every event of the chain;
/// the test also shows that both processes logged the run and that the reading under the grant reached the record, so a sweep over nothing cannot pass.
/// </summary>
[Trait("Category", "Database")]
public sealed class FullFlowLogTests
{
    private static readonly string[] Presses = ["/lotes/1/amostra", "/lotes/1/revisao/itens/1/revisado", "/lotes/1/revisao/aprovar"];

    private static readonly string[] Reads = ["/lotes", "/lotes/novo", "/lotes/1", "/lotes/1/revisao", "/acervo", "/acervo/itens/1", "/acervo/itens/1?versao=pseudonimizada"];

    [Trait("Category", "RealService")]
    [DatabaseFact]
    public async Task FullFlowLogsOfBothProcessesCarryNoSeededValue()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await LoggedHost.StartAsync(realService: true, cancellationToken);
        var (person, sender, quoted) = (host.Marker, LogMarker.Fresh(), LogMarker.Fresh());

        var reply = await host.AskAsync($"falei com {person} ontem", resumes: null, cancellationToken);
        await host.BecomeAsync(PersonFunctions.Curation, cancellationToken);
        await host.GrantAsync(cancellationToken);
        var submitted = await host.SubmitAsync(Conversation(sender, $"o arquivo cita {quoted} e {person}"), domain: 1, cancellationToken);
        List<HttpStatusCode> pressed = [];
        foreach (var route in Presses)
        {
            pressed.Add(await host.PressAsync(route, cancellationToken));
        }

        List<HttpStatusCode> read = [];
        foreach (var route in Reads)
        {
            read.Add(await host.ReadAsync(route, cancellationToken));
        }

        var record = await host.AccessRecordAsync(cancellationToken);
        var evidence = await host.StopAsync();

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (reply.Status, submitted));
        Assert.All(pressed, status => Assert.Equal(HttpStatusCode.SeeOther, status));
        Assert.All(read, status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Contains(" pseudonymized_text_read|content_read|concessao/", record, StringComparison.Ordinal);
        Assert.Empty(new[] { person, sender, quoted }.Where(seeded => record.Contains(seeded, StringComparison.Ordinal)));
        Assert.Contains("Pedido analisado pelo serviço de linguagem", host.LogText, StringComparison.Ordinal);
        Assert.Contains("\"event\": \"analyzed\"", evidence.Stderr, StringComparison.Ordinal);
        Assert.Empty(new[] { person, sender, quoted }.SelectMany(seeded => LogSweep.Leaks(evidence with { Marker = seeded })));
    }

    /// <summary>A conversation of the format with one message; the values are markers, which need no escaping in JSON.</summary>
    private static string Conversation(string sender, string text) =>
        $$"""{"formato":"cdg-conversa/1","mensagens":[{"id":"m0","remetente":"{{sender}}","instante":"2031-03-04T08:00:00Z","texto":"{{text}}"}]}""";
}
