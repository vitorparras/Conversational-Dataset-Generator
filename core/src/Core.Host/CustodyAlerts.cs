using System.Net.Mail;
using System.Text;

namespace Core.Host;

/// <summary>
/// The warning by e-mail of a chain of custody that broke or a seal overdue, sent from the sender declared to the one mailbox of <c>Mail:AlertRecipient</c>, never to an address of the registry.
/// A condition is warned when it passes from none to standing, with one attempt whatever the sending gives, and again only after it ended and came back. What stands is kept in memory, so a
/// start with a condition standing warns once more. With no server or no mailbox declared nothing is sent, and the log of the verification is all there is.
/// </summary>
internal sealed class CustodyAlerts(MailServer? server, Func<MailMessage, CancellationToken, Task> send, ILogger<CustodyAlerts> logger)
{
    /// <summary>The body of the warning of a chain broken.</summary>
    internal const string ChainBrokenText =
        "A verificação periódica achou a cadeia de custódia quebrada, ou a escrita ainda bloqueada por uma verificação que falhou: nada novo é gravado até a cadeia ser restaurada. " +
        "O log do núcleo diz em que evento ela deixou de conferir.";

    // Only the periodic verification calls, one round at a time, so the set is never shared.
    private readonly HashSet<CustodyAlert> standing = [];

    /// <summary>Takes what the last round saw of the condition: its warning in words, which is the body sent, or null when it does not stand.</summary>
    internal async Task SeeAsync(CustodyAlert alert, string? warning, CancellationToken cancellationToken)
    {
        if (warning is null)
        {
            _ = standing.Remove(alert);
            return;
        }

        if (!standing.Add(alert) || server is not { AlertRecipient: { } recipient })
        {
            return;
        }

        if (server.Transport == MailTransport.Tls)
        {
            logger.AlertNotSentOverTls(alert);
            return;
        }

        using var message = new MailMessage(server.Sender, recipient, SubjectOf(alert), warning) { SubjectEncoding = Encoding.UTF8, BodyEncoding = Encoding.UTF8 };
        try
        {
            await send(message, cancellationToken).ConfigureAwait(false);
            logger.AlertSent(alert);
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            logger.AlertNotSent(alert, failure.GetType().Name);
        }
    }

    private static string SubjectOf(CustodyAlert alert) => alert switch
    {
        CustodyAlert.ChainBroken => "Cadeia de custódia quebrada",
        CustodyAlert.SealOverdue => "Selo da cadeia de custódia vencido",
        _ => throw new ArgumentOutOfRangeException(nameof(alert), alert, "The condition is not one the warning knows."),
    };
}
