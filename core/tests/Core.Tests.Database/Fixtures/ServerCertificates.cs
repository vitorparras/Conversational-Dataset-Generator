using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// An authority made for the test run and the certificate it signs for the test server, valid for localhost and the loopback addresses,
/// all in PEM. The key of the authority is thrown away, so nothing else is ever signed by it.
/// </summary>
internal sealed record ServerCertificates(string AuthorityPem, string CertificatePem, string KeyPem)
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";

    // A container the mutation step reuses outlives the test server that started it, so the certificates outlive the run by far.
    private static readonly TimeSpan Validity = TimeSpan.FromDays(7);

    public static ServerCertificates Issue() => Issue("localhost", IPAddress.Loopback, IPAddress.IPv6Loopback);

    /// <summary>The same pair, with the server certificate valid only for the name and addresses given.</summary>
    public static ServerCertificates Issue(string name, params IPAddress[] addresses)
    {
        var from = DateTimeOffset.UtcNow.AddMinutes(-5);
        using var authorityKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var authorityRequest = new CertificateRequest("CN=zqx-autoridade-teste", authorityKey, HashAlgorithmName.SHA256);
        authorityRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, pathLengthConstraint: 0, critical: true));
        authorityRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
        authorityRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(authorityRequest.PublicKey, critical: false));
        using var authority = authorityRequest.CreateSelfSigned(from, from + Validity);

        using var serverKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var serverRequest = new CertificateRequest("CN=" + name, serverKey, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        foreach (var address in addresses)
        {
            names.AddIpAddress(address);
        }

        serverRequest.CertificateExtensions.Add(names.Build());
        serverRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(ServerAuthentication)], critical: false));
        serverRequest.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(authority, includeKeyIdentifier: true, includeIssuerAndSerial: false));
        var serial = RandomNumberGenerator.GetBytes(16);
        serial[0] &= 0x7F;
        using var server = serverRequest.Create(authority, from, from + Validity, serial);
        return new(authority.ExportCertificatePem(), server.ExportCertificatePem(), serverKey.ExportPkcs8PrivateKeyPem());
    }
}
