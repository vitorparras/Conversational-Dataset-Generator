using System.Net.Mail;
using Microsoft.Extensions.Logging;

namespace Core.Host.Tests;

/// <summary>
/// The warning by e-mail of a chain that broke or a seal overdue (escopo na issue #1135): it goes from the sender declared to the mailbox of <c>Mail:AlertRecipient</c>
/// when a condition passes from none to standing, once per passage, whatever the sending gives; with no server or no mailbox nothing is sent, and over <c>Tls</c> nothing
/// is sent and the log says why. The log never carries the mailbox.
/// </summary>
public sealed class ChainAlertsTests : IDisposable
{
    private const string Recipient = "zqx-alerta@example.test";
    private const string Sender = "zqx@example.test";
    private const string Warning = "ZQX-AVISO-1135";

    private readonly RecordedLog log = new();
    private readonly LoggerFactory loggers;
    private readonly List<(string From, string To, string Subject, string Body)> sent = [];

    public ChainAlertsTests()
    {
        loggers = new LoggerFactory([log]);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AChainThatBreaksIsWarnedFromTheSenderToTheRecipientAndTheLogSaysSoWithoutTheMailbox()
    {
        var alerts = Alerts(Server());

        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);

        Assert.Equal([(Sender, Recipient, "Cadeia de custódia quebrada", Warning)], sent);
        Assert.Equal(["Information: Aviso por e-mail enviado: ChainBroken"], log.Lines);
    }

    [Fact]
    public async Task ASealOverdueIsWarnedWithItsOwnSubject()
    {
        var alerts = Alerts(Server());

        await alerts.SeeAsync(ChainAlert.SealOverdue, Warning, Token);

        Assert.Equal("Selo da cadeia de custódia vencido", Assert.Single(sent).Subject);
    }

    [Fact]
    public async Task AConditionThatLastsIsNotWarnedAgain()
    {
        var alerts = Alerts(Server());

        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);
        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);
        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);

        _ = Assert.Single(sent);
    }

    [Fact]
    public async Task AConditionThatEndsAndComesBackIsWarnedAgain()
    {
        var alerts = Alerts(Server());

        await alerts.SeeAsync(ChainAlert.SealOverdue, Warning, Token);
        await alerts.SeeAsync(ChainAlert.SealOverdue, warning: null, Token);
        await alerts.SeeAsync(ChainAlert.SealOverdue, Warning, Token);

        Assert.Equal(2, sent.Count);
    }

    [Fact]
    public async Task EachConditionIsWarnedOnItsOwn()
    {
        var alerts = Alerts(Server());

        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);
        await alerts.SeeAsync(ChainAlert.SealOverdue, Warning, Token);

        Assert.Equal(["Cadeia de custódia quebrada", "Selo da cadeia de custódia vencido"], sent.Select(message => message.Subject));
    }

    [Fact]
    public async Task WithNoServerDeclaredNothingIsSentAndNothingIsWritten()
    {
        var alerts = Alerts(server: null);

        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);

        Assert.Equal((0, 0), (sent.Count, log.Lines.Count));
    }

    [Fact]
    public async Task WithAServerButNoRecipientNothingIsSent()
    {
        var alerts = Alerts(Server() with { AlertRecipient = null });

        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);

        Assert.Empty(sent);
    }

    [Fact]
    public async Task OverTlsNothingIsSentAndTheLogSaysWhyOncePerPassage()
    {
        var alerts = Alerts(Server() with { Transport = MailTransport.Tls });

        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);
        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);

        Assert.Empty(sent);
        var line = Assert.Single(log.Lines);
        Assert.StartsWith("Warning: Aviso por e-mail não enviado: ChainBroken; o transporte Tls", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASendingThatFailsIsWrittenWithItsTypeAloneAndIsNotTriedAgainWhileTheConditionLasts()
    {
        var tries = 0;
        var alerts = new ChainAlerts(
            Server(),
            (_, _) =>
            {
                tries++;
                return Task.FromException(new SmtpException($"ZQX-FALHA {Recipient}"));
            },
            loggers.CreateLogger<ChainAlerts>());

        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);
        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);

        Assert.Equal(1, tries);
        Assert.Equal(["Error: Aviso por e-mail não enviado: ChainBroken, falha SmtpException; sai outro só quando a condição acabar e voltar"], log.Lines);
    }

    [Fact]
    public async Task ASenderThatIsNoAddressIsWrittenAsAFailureOfTheSendingAndNeverReachesTheVerification()
    {
        var alerts = Alerts(Server() with { Sender = "zqx-sem-arroba" });

        await alerts.SeeAsync(ChainAlert.ChainBroken, Warning, Token);

        Assert.Empty(sent);
        Assert.Equal(["Error: Aviso por e-mail não enviado: ChainBroken, falha FormatException; sai outro só quando a condição acabar e voltar"], log.Lines);
    }

    public void Dispose()
    {
        loggers.Dispose();
        log.Dispose();
    }

    private static MailServer Server() => new("zqx-smtp.example.test", 587, Sender, MailTransport.StartTls, User: null) { AlertRecipient = Recipient };

    private ChainAlerts Alerts(MailServer? server) =>
        new(server, (message, _) => RecordAsync(message), loggers.CreateLogger<ChainAlerts>());

    private Task RecordAsync(MailMessage message)
    {
        sent.Add((message.From!.Address, Assert.Single(message.To).Address, message.Subject, message.Body));
        return Task.CompletedTask;
    }
}
