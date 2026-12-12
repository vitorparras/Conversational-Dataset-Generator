using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Time.Testing;

namespace Core.Host.Tests;

/// <summary>
/// The sending never speaks in clear (escopo na issue #1135, policy 009): a server that cannot raise the channel to TLS gets no sender, no address and no message. A server that never
/// answers is given up when the limit of 30 seconds passes, so it does not hold the verification that awaits the warning (#1185).
/// </summary>
public sealed class MailSendingTests
{
    [Fact]
    public async Task AServerThatOffersNoStartTlsIsRefusedBeforeTheSenderIsSaid()
    {
        var token = TestContext.Current.CancellationToken;
        var port = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var heard = ListenAsync(port, token);
        var server = new MailServer("127.0.0.1", await port.Task, "zqx@example.test", MailTransport.StartTls, User: null);
        using var message = new MailMessage("zqx@example.test", "zqx-alerta@example.test", "ZQX-ASSUNTO-1135", "ZQX-CORPO-1135");

        _ = await Assert.ThrowsAsync<SmtpException>(() => MailSending.SendAsync(server, password: null, message, token));

        var said = await heard;
        Assert.StartsWith("EHLO ", said, StringComparison.Ordinal);
        Assert.DoesNotContain("MAIL FROM", said, StringComparison.Ordinal);
        Assert.DoesNotContain("ZQX-CORPO-1135", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoServerDeclaredTheSendingDoesNothing()
    {
        using var mail = new MailMessage("zqx@example.test", "zqx-alerta@example.test", "ZQX", "ZQX");

        var failure = await Record.ExceptionAsync(() => MailSending.Over(new Dictionary<string, string>(), TimeProvider.System)(mail, TestContext.Current.CancellationToken));

        Assert.Null(failure);
    }

    [Fact]
    public async Task AServerThatNeverAnswersIsGivenUpWhenTheThirtySecondsPassAndNotBefore()
    {
        var token = TestContext.Current.CancellationToken;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var time = new FakeTimeProvider();
        var values = new Dictionary<string, string>
        {
            [MailConfiguration.HostPath] = "127.0.0.1",
            [MailConfiguration.PortPath] = ((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture),
            [MailConfiguration.SenderPath] = "zqx@example.test",
            [MailConfiguration.TransportPath] = nameof(MailTransport.StartTls),
        };

        var sending = SendAsync(MailSending.Over(values, time), token);
        using var silent = await listener.AcceptTcpClientAsync(token);
        time.Advance(TimeSpan.FromSeconds(29));
        var heldBefore = await Task.WhenAny(sending, Task.Delay(TimeSpan.FromMilliseconds(500), token)) != sending;
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.True(heldBefore, "The sending was given up before the limit passed.");
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending.WaitAsync(TimeSpan.FromSeconds(10), token));
    }

    private static async Task SendAsync(Func<MailMessage, CancellationToken, Task> sending, CancellationToken cancellationToken)
    {
        using var mail = new MailMessage("zqx@example.test", "zqx-alerta@example.test", "ZQX-ASSUNTO-1185", "ZQX-CORPO-1185");
        await sending(mail, cancellationToken);
    }

    /// <summary>A server that greets, answers the greeting with no STARTTLS among its extensions, and keeps all the client says until it hangs up.</summary>
    private static async Task<string> ListenAsync(TaskCompletionSource<int> port, CancellationToken cancellationToken)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        port.SetResult(((IPEndPoint)listener.LocalEndpoint).Port);
        using var client = await listener.AcceptTcpClientAsync(cancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync("220 zqx ESMTP\r\n"u8.ToArray(), cancellationToken);
        var said = new StringBuilder();
        var buffer = new byte[1024];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            var text = Encoding.ASCII.GetString(buffer, 0, read);
            _ = said.Append(text);
            await stream.WriteAsync(Encoding.ASCII.GetBytes(text.StartsWith("EHLO", StringComparison.Ordinal) ? "250-zqx\r\n250 SIZE 1000\r\n" : "500 zqx\r\n"), cancellationToken);
        }

        return said.ToString();
    }
}
