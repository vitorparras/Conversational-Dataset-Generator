using System.Net;
using System.Net.Mail;

namespace Core.Host;

/// <summary>
/// The sending of a message through the server of e-mail declared, with the platform's client, over a channel raised to TLS by StartTls before the sender, the address or the message are said:
/// a server that does not offer it gets nothing, and the client cannot cipher from the first byte, so <see cref="MailTransport.Tls"/> is not sent at all.
/// </summary>
internal static class MailSending
{
    // The sending is awaited inside the round of the verification, so a server that holds the connection must not hold the round.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>The sending over the server the configuration declared, with the password, which is read here alone; nothing goes when no server is declared.</summary>
    internal static Func<MailMessage, CancellationToken, Task> Over(IReadOnlyDictionary<string, string> values)
    {
        var server = MailConfiguration.Declaration(values);
        var password = values.GetValueOrDefault(MailConfiguration.PasswordPath);
        return (mail, cancellationToken) => server is null ? Task.CompletedTask : SendAsync(server, password, mail, cancellationToken);
    }

    /// <summary>Sends the message, or throws what the client met.</summary>
    internal static async Task SendAsync(MailServer server, string? password, MailMessage mail, CancellationToken cancellationToken)
    {
        using var client = new SmtpClient(server.Host, server.Port)
        {
            EnableSsl = true,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Credentials = server.User is { } user ? new NetworkCredential(user, password) : null,
        };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Limit);
        await client.SendMailAsync(mail, limit.Token).ConfigureAwait(false);
    }
}
