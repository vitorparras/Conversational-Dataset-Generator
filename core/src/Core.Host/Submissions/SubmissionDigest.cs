using Core.Persistence.Ingestion;

namespace Core.Host.Submissions;

/// <summary>
/// The digest the origin informed for the file, read from what was typed: MD5 or SHA-1, with its algorithm, kept as informed. It is never checked against the file and never enters the
/// chain, where the SHA-256 the submission computes is the one digest that counts.
/// </summary>
internal static class SubmissionDigest
{
    private static readonly Dictionary<string, int> Lengths = new(StringComparer.Ordinal) { ["md5"] = 32, ["sha1"] = 40 };

    /// <summary>The code of what is wrong: <c>missing</c> when only half was informed, <c>invalid</c> when the digest is not in the shape of its algorithm; none when nothing was informed or all is right.</summary>
    /// <param name="request">The request, whose file is not read.</param>
    internal static string? Problem(SubmissionRequest request) => (request.DigestAlgorithm, Typed(request)) switch
    {
        (null, null) => null,
        (null, _) or (_, null) => "missing",
        var (algorithm, digest) => Lengths.TryGetValue(algorithm, out var length) && digest.Length == length && digest.All(char.IsAsciiHexDigit) ? null : "invalid",
    };

    /// <summary>The digest informed, in lowercase, with its algorithm; none when nothing was informed or what was is at fault.</summary>
    /// <param name="request">The request, whose file is not read.</param>
    internal static DeclaredDigest? Of(SubmissionRequest request) =>
        Problem(request) is null && request.DigestAlgorithm is { } algorithm && Typed(request) is { } digest
            ? new DeclaredDigest(algorithm, Convert.ToHexStringLower(Convert.FromHexString(digest)))
            : null;

    private static string? Typed(SubmissionRequest request) => request.DeclaredDigest?.Trim() is { Length: > 0 } digest ? digest : null;
}
