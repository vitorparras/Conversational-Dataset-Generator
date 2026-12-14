using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace SemgrepSamples;

internal static class Sample
{
    [SuppressMessage("Security", "S4790", Justification = "Planted on purpose: the test of the semgrep crypto rule must find these weak hashes.")]
    [SuppressMessage("Security", "S5547", Justification = "Planted on purpose: the test of the semgrep crypto rule must find these weak ciphers.")]
    internal static void Digest(byte[] data)
    {
        // ruleid: weak-crypto-csharp
        _ = MD5.HashData(data);
        // ruleid: weak-crypto-csharp
        using var sha1 = SHA1.Create();
        // ruleid: weak-crypto-csharp
        using var des = new DESCryptoServiceProvider();
        using var aes = Aes.Create();
        // ruleid: weak-crypto-csharp
        aes.Mode = CipherMode.ECB;
        // ok: weak-crypto-csharp
        _ = SHA256.HashData(data);
        // ok: weak-crypto-csharp
        aes.Mode = CipherMode.CBC;
        // ruleid: weak-crypto-csharp
        _ = aes.EncryptEcb(data, PaddingMode.PKCS7);
        // ruleid: weak-crypto-csharp
        _ = Rfc2898DeriveBytes.Pbkdf2(data, data, 100000, HashAlgorithmName.SHA1, 32);
        // ok: weak-crypto-csharp
        _ = Rfc2898DeriveBytes.Pbkdf2(data, data, 100000, HashAlgorithmName.SHA256, 32);
    }
}
