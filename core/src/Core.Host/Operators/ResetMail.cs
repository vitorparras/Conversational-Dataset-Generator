using System.Net.Mail;
using System.Text;

namespace Core.Host.Operators;

/// <summary>
/// The message that takes the link of a reset to the address of the person, from the sender declared. With no server declared, or one over <see cref="MailTransport.Tls"/>, which the
/// sending does not speak, nothing is sent and the link is handed over by hand. A failure is written with its type alone, never the address, the link nor the answer of the server.
/// </summary>
internal sealed class ResetMail
{
    internal const string Subject = "Definir a senha";

    private readonly MailServer? server;
    private readonly Func<MailMessage, CancellationToken, Task> send;
    private readonly ILoggerFactory logs;

    internal ResetMail(MailServer? server, Func<MailMessage, CancellationToken, Task> send, ILoggerFactory logs)
    {
        this.server = server;
        this.send = send;
        this.logs = logs;
    }

    /// <summary>Whether a message can be sent at all; when not, no screen promises one.</summary>
    internal bool Ready => server is { Transport: not MailTransport.Tls };

    /// <summary>Sends the link to the address and says whether it went; a failure the host can report is answered with false, so the screen offers the link by hand.</summary>
    internal async Task<bool> SendAsync(string address, string link, CancellationToken cancellationToken)
    {
        if (server is not { Transport: not MailTransport.Tls } ready)
        {
            return false;
        }

        try
        {
            using var message = new MailMessage(ready.Sender, address, Subject, BodyOf(link)) { SubjectEncoding = Encoding.UTF8, BodyEncoding = Encoding.UTF8 };
            await send(message, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception failure) when (ServingFailure.CanReport(failure) && !cancellationToken.IsCancellationRequested)
        {
            logs.CreateLogger<ResetMail>().ResetLinkNotSent(failure.GetType().Name);
            return false;
        }
    }

    private static string BodyOf(string link) =>
        "Quem administra o sistema repôs a sua senha, e a senha antiga deixou de valer. Abra o link abaixo para definir a senha nova. " +
        "Ele vale uma única vez e por tempo limitado; se não esperava esta mensagem, avise quem administra o sistema." + Environment.NewLine + Environment.NewLine + link;
}
