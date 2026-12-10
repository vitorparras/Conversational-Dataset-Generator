using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Core.Persistence.Connection;
using Npgsql;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// A loopback listener that answers every request for an encrypted channel: with a refusal when it has no certificate, or with a
/// handshake under the certificate it is given. It counts the clients that went on to send anything after that answer, or that never
/// asked for the channel. The data source is the configured one, trusting the authority in the file given, if any.
/// </summary>
internal sealed class ChannelServer : IAsyncDisposable
{
    // The driver may first ask for a channel of its own kind, which this server declines before the request for TLS.
    private const int GssEncryptionRequest = 80_877_104;
    private const int TlsRequest = 80_877_103;

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stopping = new();
    private readonly X509Certificate2? certificate;
    private readonly Task serving;
    private int clientsThatWentOn;

    public ChannelServer(X509Certificate2? certificate, string? rootCertificateFile = null)
    {
        this.certificate = certificate;
        listener.Start();
        serving = ServeAsync();
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Database:Host"] = $"{IPAddress.Loopback}:{((IPEndPoint)listener.LocalEndpoint).Port}",
            ["Database:Name"] = "zqx_database",
            ["Database:Username"] = "zqx_app",
            ["Database:Password"] = UnreachableServer.Password,
        };
        if (rootCertificateFile is not null)
        {
            values["Database:RootCertificateFile"] = rootCertificateFile;
        }

        DataSource = NpgsqlDataSource.Create(DatabaseConfiguration.Read(values).ConnectionString!);
    }

    public NpgsqlDataSource DataSource { get; }

    public int ClientsThatWentOn => Volatile.Read(ref clientsThatWentOn);

    public async ValueTask DisposeAsync()
    {
        await DataSource.DisposeAsync();
        await stopping.CancelAsync();
        listener.Dispose();
        await serving.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        stopping.Dispose();
    }

    private async Task ServeAsync()
    {
        while (!stopping.IsCancellationRequested)
        {
            using var client = await listener.AcceptTcpClientAsync(stopping.Token);
            try
            {
                await AnswerAsync(client.GetStream());
            }
            catch (Exception exception) when (exception is IOException or AuthenticationException)
            {
                // A client that drops the connection while the channel is set up went no further.
            }
        }
    }

    private async Task AnswerAsync(Stream stream)
    {
        var request = new byte[8];
        await stream.ReadExactlyAsync(request, stopping.Token);
        if (BinaryPrimitives.ReadInt32BigEndian(request.AsSpan(4)) == GssEncryptionRequest)
        {
            stream.WriteByte((byte)'N');
            await stream.ReadExactlyAsync(request, stopping.Token);
        }

        if (BinaryPrimitives.ReadInt32BigEndian(request.AsSpan(4)) != TlsRequest)
        {
            _ = Interlocked.Increment(ref clientsThatWentOn);
            return;
        }

        stream.WriteByte(certificate is null ? (byte)'N' : (byte)'S');
        if (certificate is null)
        {
            await CountIfItWentOnAsync(stream);
            return;
        }

        await using var channel = new SslStream(stream);
        await channel.AuthenticateAsServerAsync(certificate);
        await CountIfItWentOnAsync(channel);
    }

    private async Task CountIfItWentOnAsync(Stream stream)
    {
        if (await stream.ReadAsync(new byte[1], stopping.Token) > 0)
        {
            _ = Interlocked.Increment(ref clientsThatWentOn);
        }
    }
}
