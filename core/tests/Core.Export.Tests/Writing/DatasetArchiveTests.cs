using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using Core.Export.Writing;
using static Core.Export.Tests.Writing.DatasetCase;

namespace Core.Export.Tests.Writing;

/// <summary>The archive and the digest of the set.</summary>
public sealed class DatasetArchiveTests
{
    [Fact]
    public void SameStateGivesTheSameBytes()
    {
        Assert.Equal(ArchiveOf(Content), ArchiveOf(Reversed));
        Assert.Equal(DigestOf(Content), DigestOf(Reversed));
    }

    [Fact]
    public void CultureOfWhoWritesChangesNoByte()
    {
        var content = Content with { Selection = Content.Selection with { Ratio = 1.5m } };
        var expected = ArchiveOf(content);
        var before = CultureInfo.CurrentCulture;
        var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        (other.NumberFormat.NumberDecimalSeparator, other.DateTimeFormat.DateSeparator, other.DateTimeFormat.TimeSeparator) = (",", ".", ".");
        try
        {
            CultureInfo.CurrentCulture = other;

            Assert.Equal("1,5", 1.5m.ToString(CultureInfo.CurrentCulture));
            Assert.Equal(expected, ArchiveOf(content));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void SameMomentToldInAnotherOffsetGivesTheSameBytes()
    {
        var elsewhere = Content with { Items = [.. Content.Items.Select(item => item with { SaidAt = item.SaidAt!.Value.ToOffset(TimeSpan.FromHours(-9)) })] };

        Assert.NotEqual(Content.Items[0].SaidAt!.Value.Day, elsewhere.Items[0].SaidAt!.Value.Day);
        Assert.Equal(ArchiveOf(Content), ArchiveOf(elsewhere));
    }

    [Fact]
    public void OneCharacterChangesTheDigest()
    {
        var text = Content with { Items = [Content.Items[0] with { Text = Content.Items[0].Text + "." }, .. Content.Items.Skip(1)] };
        var reading = Content with { Readings = [Reading with { Principal = "zqx-cat-a" }, .. Content.Readings.Skip(1)] };

        Assert.Equal(3, new[] { DigestOf(Content), DigestOf(text), DigestOf(reading) }.Distinct().Count());
    }

    [Fact]
    public void ArchiveCarriesNoMoment()
    {
        using var archive = new ZipArchive(new MemoryStream(ArchiveOf(Content)));

        Assert.Equal(
            ["manifesto.json", "RESUMOS", "anotacoes.jsonl", "arbitragens.jsonl", "campanha.json", "ficha.md", "fora.jsonl", "itens.jsonl", "medidas.json", "sanitizacao.jsonl", "taxonomia.json"],
            archive.Entries.Select(entry => entry.FullName));
        Assert.All(archive.Entries, entry => Assert.Equal(new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), entry.LastWriteTime.DateTime));
    }

    [Fact]
    public void EveryFileButTheManifestIsCheckedByTheListOfDigests()
    {
        using var archive = new ZipArchive(new MemoryStream(ArchiveOf(Content)));
        using var sums = new StreamReader(archive.GetEntry(DatasetArchive.SumsName)!.Open());

        var written = archive.Entries.Where(entry => entry.FullName is not ("manifesto.json" or DatasetArchive.SumsName)).Select(entry =>
        {
            using var content = entry.Open();
            return $"{Convert.ToHexStringLower(SHA256.HashData(content))}  {entry.FullName}\n";
        });

        Assert.Equal(string.Concat(written), sums.ReadToEnd());
    }

    private static byte[] ArchiveOf(DatasetContent content) => DatasetArchive.Of(ManifestOf(content), DatasetWriter.Of(content));
}
