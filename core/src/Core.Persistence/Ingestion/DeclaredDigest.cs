namespace Core.Persistence.Ingestion;

/// <summary>
/// The digest the origin informed for the file it handed over, with the algorithm it was computed with, kept as informed: it is shown, never checked against the bytes and never part of
/// the chain, where the SHA-256 the submission computed is the one digest that counts.
/// </summary>
/// <param name="Algorithm">The code of the algorithm: <c>md5</c> or <c>sha1</c>.</param>
/// <param name="Value">The digest, in lowercase hexadecimal.</param>
public sealed record DeclaredDigest(string Algorithm, string Value);
