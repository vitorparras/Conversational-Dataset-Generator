using System.Net;
using System.Security.Cryptography.X509Certificates;
using Core.Persistence.ServerGuarantees;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Startup;
using Core.Tests.Support.Net;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The application's connection only goes through an encrypted channel to a verified server: before one, it sends nothing of its own, and a
/// server that does not give one is a refusal that says what to check.
/// </summary>
public sealed class EncryptedChannelRefusalTests
{
    private const string Refusal =
        "o servidor de banco não respondeu com canal cifrado verificado: confira o endereço configurado, se o servidor aceita conexões com TLS " +
        "e se a autoridade que assinou o certificado dele está em Database:RootCertificateFile ou na confiança do sistema";

    [Fact]
    public async Task ServerWithoutAnEncryptedChannelIsARefusalNamingTheChannel()
    {
        await using var server = new ChannelServer(certificate: null);
        var check = new RlsForceCheck(server.DataSource);

        var result = await check.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal((CheckStatus.Failed, "Database:Host", Refusal, 0), (result.Status, result.ExpectedSource, result.Message, server.ClientsThatWentOn));
    }

    [Fact]
    public async Task ServerWhoseCertificateNoTrustedAuthoritySignedIsARefusalNamingTheChannel()
    {
        using var pem = X509Certificate2.CreateFromPemFile(SharedTlsMaterial.CertificatePath, SharedTlsMaterial.KeyPath);
        using var certificate = X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pfx), password: null);
        await using var server = new ChannelServer(certificate);
        var check = new RlsForceCheck(server.DataSource);

        var result = await check.RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal((CheckStatus.Failed, "Database:Host", Refusal, 0), (result.Status, result.ExpectedSource, result.Message, server.ClientsThatWentOn));
    }

    [Fact]
    public async Task ServerWhoseTrustedCertificateNamesAnotherHostIsARefusalNamingTheChannel()
    {
        var (result, wentOn) = await ProbeTrustingAsync(ServerCertificates.Issue("zqx-outro-servidor.invalid"));

        Assert.Equal((CheckStatus.Failed, "Database:Host", Refusal, 0), (result.Status, result.ExpectedSource, result.Message, wentOn));
    }

    // The control of the case above: the same kind of pair, named for the address, is a channel the client goes on through.
    [Fact]
    public async Task ServerWhoseTrustedCertificateNamesItsAddressIsAChannelTheClientGoesOnThrough()
    {
        var (_, wentOn) = await ProbeTrustingAsync(ServerCertificates.Issue("localhost", IPAddress.Loopback));

        Assert.True(wentOn > 0, "o cliente não seguiu pelo canal de um certificado válido para o endereço");
    }

    private static async Task<(CheckResult Result, int WentOn)> ProbeTrustingAsync(ServerCertificates pair)
    {
        var authority = Path.Combine(Path.GetTempPath(), "cdg-test-channel-" + Path.GetRandomFileName() + ".crt");
        try
        {
            await File.WriteAllTextAsync(authority, pair.AuthorityPem, TestContext.Current.CancellationToken);
            using var pem = X509Certificate2.CreateFromPem(pair.CertificatePem, pair.KeyPem);
            using var certificate = X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pfx), password: null);
            await using var server = new ChannelServer(certificate, authority);

            var result = await new RlsForceCheck(server.DataSource).RunAsync(TestContext.Current.CancellationToken);
            return (result, server.ClientsThatWentOn);
        }
        finally
        {
            File.Delete(authority);
        }
    }
}
