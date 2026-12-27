using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Core.Export.Writing;

/// <summary>Puts the files together. The digest of the set is the one of the list of digests, so whoever receives it checks it with no program of ours.</summary>
public static class DatasetArchive
{
    /// <summary>The name of the list of digests.</summary>
    public const string SumsName = "RESUMOS";

    // The first moment the format of the archive can carry, so that it tells nothing of when it was made.
    private static readonly DateTimeOffset NoMoment = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The list of the digests of the files, by name, in the form <c>sha256sum</c> checks.</summary>
    public static DatasetFile SumsOf(IEnumerable<DatasetFile> files) =>
        DatasetJson.Lines(SumsName, files.OrderBy(file => file.Name, StringComparer.Ordinal).Select(file => $"{DigestOf(file)}  {file.Name}"));

    /// <summary>The digest of a file; of the list of digests, it is the one of the set.</summary>
    public static string DigestOf(DatasetFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return Convert.ToHexStringLower(SHA256.HashData(file.Content.Span));
    }

    /// <summary>The archive with the manifest, the list of digests and the files.</summary>
    public static byte[] Of(DatasetFile manifest, IReadOnlyCollection<DatasetFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        using var written = new MemoryStream();
        using (var archive = new ZipArchive(written, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8))
        {
            foreach (var file in new[] { manifest, SumsOf(files) }.Concat(files.OrderBy(file => file.Name, StringComparer.Ordinal)))
            {
                var entry = archive.CreateEntry(file.Name);
                entry.LastWriteTime = NoMoment;
                using var content = entry.Open();
                content.Write(file.Content.Span);
            }
        }

        return written.ToArray();
    }
}
