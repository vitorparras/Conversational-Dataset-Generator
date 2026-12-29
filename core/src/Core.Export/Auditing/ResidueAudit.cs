using System.Globalization;
using Core.Boundary.Contracts;
using Core.Export.Writing;
using Core.Ingestion.Contracts.Residue;

namespace Core.Export.Auditing;

/// <summary>
/// Looks for what should not leave in the bytes that would: a document, a contact and a name of the reversal map block, and a word taken for a name, a date, a holiday and a year only
/// warn, since a doubt that blocks teaches whoever operates to ignore the notice. The synthetic set of the sanitization, made to look like personal data, is not read: it is known by its bytes and never
/// by its name, so one byte more and it is read as any other file.
/// </summary>
public sealed class ResidueAudit
{
    private readonly IResidueForms forms;
    private readonly ITextBoundaries boundaries;

    /// <summary>An audit that reads by the forms and the boundaries given.</summary>
    /// <param name="forms">Reads the forms in a text.</param>
    /// <param name="boundaries">Splits a text into its code points.</param>
    public ResidueAudit(IResidueForms forms, ITextBoundaries boundaries)
    {
        this.forms = forms;
        this.boundaries = boundaries;
    }

    /// <summary>What is found in the files, every one of them.</summary>
    /// <param name="files">The files as they would leave.</param>
    /// <param name="knowledge">The names, the suspicions and the releases.</param>
    /// <exception cref="InvalidDataException">A file cannot be read.</exception>
    public ResidueReport Find(IReadOnlyCollection<AuditedFile> files, AuditKnowledge knowledge)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(knowledge);
        // The messages of a conversation come with one and the same set of names: an index for each would grow as the messages times the names.
        var indexes = new Dictionary<IReadOnlyCollection<string>, NameIndex>(ReferenceEqualityComparer.Instance);
        foreach (var names in knowledge.Names.Values.Where(names => !indexes.ContainsKey(names)))
        {
            indexes.Add(names, new NameIndex(names.Select(forms.Words)));
        }

        var everyone = new NameIndex(indexes.Keys.SelectMany(names => names).Select(forms.Words));
        var released = knowledge.Released.ToHashSet();
        var elsewhere = knowledge.Released.Where(stretch => stretch.File != DatasetWriter.ItemsName).Select(stretch => (stretch.Kind, stretch.Digest)).ToHashSet();
        var synthetic = DatasetSanitizationFile.Of().Content;
        List<AuditedText> texts =
        [
            .. files.Where(file => !file.Content.Span.SequenceEqual(synthetic.Span)).SelectMany(AuditedTexts.Of)
                .Where(text => !knowledge.Names.ContainsKey(text.Text) && !IsInstant(text.Text))
        ];
        List<ResidueFinding> findings = [];
        foreach (var text in texts)
        {
            // A record of no known conversation answers for every name; one whose code no names came for is told as unchecked besides.
            var names = text.Code is { } code && knowledge.Names.TryGetValue(code, out var own) ? indexes[own] : everyone;
            var words = forms.Words(text.Text);
            var spans = forms.Find(text.Text).Concat(names.Find(words).Union(Suspicions(knowledge.Suspected.GetValueOrDefault(text.Text) ?? [], words)));
            findings.AddRange(Weighed(text, spans, released, elsewhere, knowledge.Models));
        }

        var uncheckedRecords = texts.Where(text => text.Code is { } code && !knowledge.Names.ContainsKey(code)).Select(text => new UncheckedRecord(text.File, text.Record)).Distinct();
        return new ResidueReport(findings, [.. uncheckedRecords], texts.Count(text => !knowledge.Suspected.ContainsKey(text.Text)));
    }

    /// <summary>What the service took for a name, but for what holds no word besides a marker.</summary>
    private static IEnumerable<ResidueSpan> Suspicions(IReadOnlyList<Occurrence> occurrences, IReadOnlyList<ResidueWord> words)
    {
        var worded = occurrences.Count == 0 ? [] : words.SelectMany(word => Enumerable.Range(word.Start, word.End - word.Start)).ToHashSet();
        return occurrences
            .Where(occurrence => Enumerable.Range(occurrence.Start, occurrence.End - occurrence.Start).Any(worded.Contains))
            .Select(occurrence => new ResidueSpan(occurrence.Start, occurrence.End, ResidueKind.SuspectedName));
    }

    private IEnumerable<ResidueFinding> Weighed(
        AuditedText text, IEnumerable<ResidueSpan> spans, HashSet<ReleasedStretch> released, HashSet<(ResidueKind Kind, string Digest)> elsewhere, IReadOnlyCollection<string> models)
    {
        var points = released.Count == 0 ? [] : boundaries.CodePoints(text.Text);
        return spans.OrderBy(span => span.Start).Select(span => new ResidueFinding(
            text.File, text.Record, text.Part, text.Code, span.Start, span.End, span.Kind, BlockingResidue.Kinds.Contains(span.Kind) && !IsReleased(span) && !IsTheModel(span)));

        // A name, an at sign and a version have the form of an address: only the whole of it, in its field, and as the items keep it.
        bool IsTheModel(ResidueSpan span) =>
            text.IsModel && span.Kind == ResidueKind.Contact && (span.Start, span.End) == (0, text.Text.Length) && models.Contains(text.Text) && HasThreeNumbers(text.Text);

        bool IsReleased(ResidueSpan span)
        {
            var digest = released.Count == 0 ? string.Empty : ReleasedStretch.DigestOf(string.Concat(points.Skip(span.Start).Take(span.End - span.Start)));
            return released.Contains(new ReleasedStretch(text.File, text.Record, text.Part, span.Start, span.End, span.Kind, digest)) || (text.File != DatasetWriter.ItemsName && elsewhere.Contains((span.Kind, digest)));
        }
    }

    /// <summary>Whether the version of the model is of three numbers; an address on the network has four.</summary>
    private static bool HasThreeNumbers(string model) => model.Split('@') is [_, var version] && version.Split('.') is { Length: 3 } numbers
        && numbers.All(number => number.Length > 0 && number.All(char.IsAsciiDigit));

    /// <summary>Whether the text is wholly an instant, which the export writes already moved.</summary>
    private static bool IsInstant(string text) => DateTimeOffset.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _);
}
