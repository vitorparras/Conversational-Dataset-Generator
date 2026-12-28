using System.Security.Cryptography;
using System.Text;
using Core.Ingestion.Contracts.Residue;

namespace Core.Export.Auditing;

/// <summary>A stretch somebody released as one kind of residue: that kind stops blocking there, and only while the same text stands there; outside the file of the items, wherever else outside it the same text stands.</summary>
/// <param name="File">The name of the file.</param>
/// <param name="Record">The record of the file.</param>
/// <param name="Part">The text of the record.</param>
/// <param name="Start">The code point offset where the stretch starts.</param>
/// <param name="End">The code point offset just past it.</param>
/// <param name="Kind">What was released; the same stretch found as another kind goes on blocking.</param>
/// <param name="Digest">The digest of the stretch, as <see cref="DigestOf" /> gives it.</param>
public sealed record ReleasedStretch(string File, int Record, int Part, int Start, int End, ResidueKind Kind, string Digest)
{
    /// <summary>The digest a release keeps of the stretch.</summary>
    /// <param name="stretch">The text of the stretch.</param>
    public static string DigestOf(string stretch) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(stretch)));

    /// <summary>The place only: a document can be guessed back from its digest.</summary>
    public override string ToString() => $"ReleasedStretch {{ File = {File}, Record = {Record}, Part = {Part}, Start = {Start}, End = {End} }}";
}
