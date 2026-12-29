using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Export.Auditing;
using Core.Export.Writing;
using Core.Persistence.Content.Exporting;

namespace Core.Host.Releasing;

/// <summary>Looks for residue in the files of a set as they would leave.</summary>
internal static class ReleaseAudit
{
    /// <summary>How many findings a production keeps: past them, the next one brings the others.</summary>
    private const int Kept = 200;

    /// <summary>The files of the set and the manifest that describes them, last and without what only a delivery has: its mark and the top of the chain.</summary>
    /// <param name="content">What the files are written from.</param>
    /// <param name="cut">What was asked.</param>
    internal static IReadOnlyList<DatasetFile> WrittenOf(DatasetContent content, DatasetCut cut)
    {
        var files = DatasetWriter.Of(content);
        return [.. files, DatasetManifest.Of(content, files, cut, new DatasetDelivery(string.Empty, 0, string.Empty))];
    }

    /// <summary>The models the items of the set were read by, as they are kept with them.</summary>
    /// <param name="content">What the files are written from.</param>
    internal static IReadOnlyCollection<string> ModelsOf(DatasetContent content) => [.. content.Items.Select(item => item.ModelVersion).OfType<string>().Distinct()];

    /// <summary>What the audit says of the files, without what only the language service would suspect, which stops nothing.</summary>
    /// <param name="files">The files, already written.</param>
    /// <param name="names">What the reversal maps say was in the texts, by the code of each item.</param>
    /// <param name="released">Where somebody released what was found in these very files.</param>
    /// <param name="models">The models kept with the items; without them, the one the manifest declares is found as any address is.</param>
    internal static ResidueReport Of(
        IReadOnlyList<DatasetFile> files, IReadOnlyDictionary<string, IReadOnlyCollection<string>> names, IReadOnlyList<FoundStretch> released, IReadOnlyCollection<string>? models = null) =>
        CompositionRoot.ResidueAuditOf().Find(
            [.. files.Select(Audited)],
            new AuditKnowledge(names, new Dictionary<string, IReadOnlyList<Occurrence>>(), released.Count == 0 ? [] : [.. released.Select(StretchesOf(files))]) { Models = models ?? [] });

    /// <summary>The texts something that stops the files was found in, whole; for what decides, and never to be shown.</summary>
    /// <param name="files">The files.</param>
    /// <param name="report">What the audit said of them.</param>
    internal static IReadOnlyCollection<string> TextsStoppedIn(IReadOnlyList<DatasetFile> files, ResidueReport report)
    {
        var places = report.Findings.Where(finding => finding.Blocks).Select(finding => (finding.File, finding.Record, finding.Part)).ToHashSet();
        return [.. files.Select(Audited).SelectMany(AuditedTexts.Of).Where(text => places.Contains((text.File, text.Record, text.Part))).Select(text => text.Text)];
    }

    /// <summary>What stops the files, to be released one by one; outside the file of the items, once for each kind and text, since one release is of every place it stands at.</summary>
    /// <param name="files">The files.</param>
    /// <param name="report">What the audit said of them.</param>
    internal static IReadOnlyList<FoundStretch> StoppingOf(IReadOnlyList<DatasetFile> files, ResidueReport report)
    {
        var stretchOf = StretchesOf(files);
        return [.. report.Findings.Where(finding => finding.Blocks)
            .Select(finding => new FoundStretch(finding.File, finding.Record, finding.Part, finding.Start, finding.End, finding.Kind) { Code = finding.Code })
            .DistinctBy(found => found.File == DatasetWriter.ItemsName ? stretchOf(found) : new ReleasedStretch(string.Empty, 0, 0, 0, 0, found.Kind, stretchOf(found).Digest))
            .Take(Kept)];
    }

    /// <summary>What is written at the place given, to be shown to who releases it; none when the audit no longer finds the same kind there, or finds it in another item.</summary>
    /// <param name="files">The files.</param>
    /// <param name="names">What the reversal maps say was in the texts, needed for a name.</param>
    /// <param name="place">The place.</param>
    internal static string? StretchOf(IReadOnlyList<DatasetFile> files, IReadOnlyDictionary<string, IReadOnlyCollection<string>> names, FoundStretch place)
    {
        DatasetFile[] its = [.. files.Where(file => file.Name == place.File)];
        return Of(its, names, []).Findings.Any(IsThere)
            ? CutOf(its.Select(Audited).SelectMany(AuditedTexts.Of).First(text => text.Record == place.Record && text.Part == place.Part).Text, place)
            : null;

        bool IsThere(ResidueFinding found) =>
            (found.Record, found.Part, found.Start, found.End, found.Kind) == (place.Record, place.Part, place.Start, place.End, place.Kind) && (place.Code is null || place.Code == found.Code);
    }

    internal static string CutOf(string text, FoundStretch place) => string.Concat(new TextBoundaries().CodePoints(text).Skip(place.Start).Take(place.End - place.Start));

    private static AuditedFile Audited(DatasetFile file) => new(file.Name, file.Content);

    // The digest of a stretch lives only here, in memory: kept, it would give a short number back by trial.
    private static Func<FoundStretch, ReleasedStretch> StretchesOf(IReadOnlyList<DatasetFile> files)
    {
        var texts = files.Select(Audited).SelectMany(AuditedTexts.Of).ToDictionary(text => (text.File, text.Record, text.Part), text => text.Text);
        return found => new ReleasedStretch(
            found.File, found.Record, found.Part, found.Start, found.End, found.Kind,
            ReleasedStretch.DigestOf(CutOf(texts[(found.File, found.Record, found.Part)], found)));
    }
}
