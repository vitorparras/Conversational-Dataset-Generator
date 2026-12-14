using System.Diagnostics.CodeAnalysis;

namespace SemgrepSamples;

internal static class Sample
{
    [SuppressMessage("Security", "S2068", Justification = "Planted on purpose: the test of the semgrep secret rule must find this literal.")]
    private const string Password =
        // ruleid: secret-literal-csharp
        "planted-value-pw";
    // ok: secret-literal-csharp
    public const string DefaultToken = "none";
    // ruleid: secret-literal-csharp
    private const string ApiKey = "planted-value-key";
    // ruleid: secret-literal-csharp
    private const string EncryptionKey = "planted-value-encryption";
    // ok: secret-literal-csharp
    private const string UrlsKey = "Host:Urls";

    // ok: secret-literal-csharp
    private const string SecretKey = "LanguageService:Secret";
    // ok: secret-literal-csharp
    private const string FirstToken = "PESSOA_1";
    // ruleid: secret-literal-csharp
    internal static string Sign(string signingKey = "planted-value-signing") => signingKey + UrlsKey;

    [SuppressMessage("Security", "S2068", Justification = "Planted on purpose: the test of the semgrep secret rule must find these literals.")]
    internal static void M()
    {
        // ruleid: secret-literal-csharp
        var secret = "planted-value-local";
        // ruleid: secret-literal-csharp
        var cs = "Host=h;Username=u;Password=planted";
    }
}
