using System.Text.RegularExpressions;
using Core.Boundary.Contracts;
using Core.Ingestion.Contracts.Residue;
using Core.Ingestion.Pseudonymizing;

namespace Core.Ingestion.Sanitizing;

/// <summary>Reads what the sanitization should have removed, by its own detectors and by the look of an address, over a text in which the markers and the digests the core writes are blanked first.</summary>
public sealed class ResidueForms : IResidueForms
{
    private const string Blank = "\uFFFD";

    /// <summary>What blanks the marker of a contact where the words beside it matter: a code point that writes no character.</summary>
    private const string ContactBlank = "\uFFFE";

    private const int MostReads = 16;

    private static readonly string Prefixes = string.Join('|', Enum.GetValues<MarkerKind>().Select(MarkerKinds.Prefix));

    // Not generated expressions, for the reason WrittenDates gives.
    private static readonly Regex Drawn = new(
        $@"(?:{Prefixes})_[0-9]{{8}}(?![0-9])|(?<![\p{{L}}0-9_])(?=[0-9]*[a-f])[0-9a-f]{{64}}(?![\p{{L}}0-9_])", RegexOptions.CultureInvariant | RegexOptions.Compiled, Regex.InfiniteMatchTimeout);

    private static readonly Regex Written = new(
        string.Join('|', Enum.GetValues<SanitizationMarker>().Select(marker => Regex.Escape(SanitizationMarkers.Text(marker)))), RegexOptions.CultureInvariant, Regex.InfiniteMatchTimeout);

    private readonly ITextBoundaries boundaries;

    /// <summary>The forms of the texts the boundaries given split.</summary>
    /// <param name="boundaries">Splits the text into its code points.</param>
    public ResidueForms(ITextBoundaries boundaries) => this.boundaries = boundaries;

    /// <inheritdoc />
    public IReadOnlyList<ResidueSpan> Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string[] points = [.. boundaries.CodePoints(Blanked(Drawn, text)).Select(point => point == "\uFF0E" ? "." : point)];
        List<ResidueSpan> found = [];

        // shortcut: at most MostReads rounds, so that no text costs more than its length; a round uncovers what was glued to the identifier the one before it found.
        for (var round = 0; round < MostReads && Identifiers(points) is { Count: > 0 } spans; round++)
        {
            foreach (var span in spans)
            {
                Array.Fill(points, Blank, span.Start, span.End - span.Start);
                found.Add(new ResidueSpan(span.Start, span.End, span.Marker == SanitizationMarker.Contact ? ResidueKind.Contact : ResidueKind.Document));
            }
        }

        return [.. found.Concat(AddressTraces.Find(points)).Concat(DateTraces.Find(points)).OrderBy(span => span.Start)];
    }

    /// <inheritdoc />
    public IReadOnlyList<ResidueWord> Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var contact = SanitizationMarkers.Text(SanitizationMarker.Contact);
        var points = boundaries.CodePoints(Blanked(Written, Blanked(Drawn, text.Replace(Blank, "?", StringComparison.Ordinal).Replace(ContactBlank, "?", StringComparison.Ordinal)).Replace(contact, string.Concat(Enumerable.Repeat(ContactBlank, contact.Length)), StringComparison.Ordinal)));
        var (words, at, spaced) = (new List<ResidueWord>(), 0, true);
        while (at < points.Count)
        {
            var (start, end) = (at, at);
            List<string> letters = [];
            for (; at < points.Count && (IdentifierPoints.IsInvisible(points[at]) || (IdentifierPoints.IsWord(points[at]) && (letters.Count == 0 || IdentifierPoints.IsDigit(points[at]) == IdentifierPoints.IsDigit(points[end - 1])))); at++)
            {
                if (!IdentifierPoints.IsInvisible(points[at]))
                {
                    start = letters.Count == 0 ? at : start;
                    letters.Add(WrittenDates.LetterOf(points[at]));
                    end = at + 1;
                }
            }

            if (letters.Count > 0)
            {
                words.Add(new ResidueWord(start, end, spaced, NameFolding.Folded(string.Concat(letters), boundaries))
                {
                    IsBeforeContact = IsBesideContact(points, end, 1),
                    IsAfterContact = IsBesideContact(points, start - 1, -1),
                });
                spaced = false;
            }
            else if (at < points.Count)
            {
                spaced |= char.IsWhiteSpace(points[at], 0);
                at++;
            }
        }

        return words;
    }

    /// <summary>Whether the marker of a contact is the first thing from the position given, in the direction given, that is neither a space nor a sign.</summary>
    private static bool IsBesideContact(IReadOnlyList<string> points, int at, int step)
    {
        while (at >= 0 && at < points.Count && points[at] is not (Blank or ContactBlank) && !IdentifierPoints.IsWord(points[at]))
        {
            at += step;
        }

        return at >= 0 && at < points.Count && points[at] == ContactBlank;
    }

    private static List<IdentifierSpan> Identifiers(string[] points) => IdentifierSpan.Joined([.. IdentifierNumbers.Find(points), .. IdentifierWords.Find(points)]);

    /// <summary>What the core writes is ASCII, so that a blank per character keeps every position.</summary>
    private static string Blanked(Regex own, string text) => own.Replace(text, match => string.Concat(Enumerable.Repeat(Blank, match.Length)));
}
