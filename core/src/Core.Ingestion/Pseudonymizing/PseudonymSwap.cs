using System.Text;
using Core.Boundary.Contracts;
using Core.Ingestion.Deciding;
using Core.Ingestion.Sanitizing;

namespace Core.Ingestion.Pseudonymizing;

/// <summary>
/// The swap of the items of one conversation (decision 0012): the marker of each referent is written in place of its span of the sanitized text, and the map of each item keeps
/// marker and original. The conversation is resolved in itself, in one draw for all its messages (decision 0057): the only maps taken are the ones of the items swapped, whose
/// markers are kept, and a referent they do not have gets a drawn one; the author of each message gets an entry under its name.
/// Two spans that overlap become one, under the referent of the one that starts first; a span ending where another starts is no overlap. A span
/// that touches an electronic address takes the whole stretch between spaces the address is in, so that no piece of it stays in the text. A span whose destination is not to
/// pseudonymize never becomes an entry: the swap stops before anything is written.
/// </summary>
public sealed class PseudonymSwap
{
    private readonly ConversationOpening conversation;

    /// <summary>The swap that cuts the text by code points and draws, in the conversation of the item, the markers a referent does not have yet.</summary>
    /// <param name="boundaries">Counts and cuts the text by code points.</param>
    /// <param name="conversation">Opens the markers of the conversation of an item, with the draw the composition root gives it.</param>
    public PseudonymSwap(ITextBoundaries boundaries, ConversationOpening conversation)
    {
        Boundaries = boundaries ?? throw new ArgumentNullException(nameof(boundaries));
        this.conversation = conversation ?? throw new ArgumentNullException(nameof(conversation));
    }

    /// <summary>Counts and cuts the text by code points, as the swap does.</summary>
    internal ITextBoundaries Boundaries { get; }

    /// <summary>The original of an occurrence in the sanitized text, cut by code points as the swap cuts it: with the whole address when it touches one.</summary>
    /// <param name="sanitized">The sanitized text the occurrence was found in.</param>
    /// <param name="occurrence">An occurrence of that text.</param>
    /// <exception cref="ArgumentOutOfRangeException">The occurrence ends before it starts or falls outside the text.</exception>
    public string Original(string sanitized, Occurrence occurrence)
    {
        var cut = Boundaries.Slice(sanitized, occurrence);
        var (start, end) = Whole(occurrence, Addresses(sanitized));
        return end - start == occurrence.End - occurrence.Start ? cut : Boundaries.Span(sanitized, start, end);
    }

    /// <summary>
    /// The original of an occurrence with its kind, to be met in a map: the piece the occurrence covers when the map holds it and not the whole address, as a map written before the swap
    /// took the address whole does.
    /// </summary>
    /// <param name="text">The text the occurrence was found in.</param>
    /// <param name="occurrence">An occurrence of that text.</param>
    /// <param name="kind">The kind of the mention, one a marker stands for.</param>
    /// <param name="isHeld">Whether the map holds an original of a kind.</param>
    public OriginalOfKind NameOf(string text, Occurrence occurrence, string kind, Func<OriginalOfKind, bool> isHeld)
    {
        var name = new OriginalOfKind(Original(text, occurrence), MarkerKinds.Of(kind)!.Value);
        var piece = name with { Original = Boundaries.Slice(text, occurrence) };
        return !isHeld(name) && isHeld(piece) ? piece : name;
    }

    /// <summary>The pseudonymized text and the entries of the map of the item.</summary>
    /// <param name="request">The sanitized text, its occurrences and, when the item is pseudonymized again, the item and its map.</param>
    /// <param name="inUseElsewhere">Whether a marker is held by another conversation, of any domain.</param>
    /// <exception cref="ArgumentException">The map is not the one of the item, or an occurrence falls outside the text or names nothing a marker stands for.</exception>
    /// <exception cref="PseudonymOfRemovedException">An occurrence is not to pseudonymize.</exception>
    public Pseudonymized Swap(SwapRequest request, Func<Marker, bool> inUseElsewhere)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(inUseElsewhere);
        Check(request, nameof(request));
        return Swapped([request], inUseElsewhere)[0];
    }

    /// <summary>The pseudonymized text and the entries of the map of each item of one conversation, in the order given, in one draw: a referent has one marker in all of them.</summary>
    /// <param name="requests">The items of the conversation, each with its sanitized text, its occurrences and the author of its message.</param>
    /// <param name="inUseElsewhere">Whether a marker is held by another conversation, of any domain.</param>
    /// <exception cref="ArgumentException">A map is not the one of its item, or an occurrence falls outside its text or names nothing a marker stands for.</exception>
    /// <exception cref="PseudonymOfRemovedException">An occurrence is not to pseudonymize.</exception>
    public IReadOnlyList<Pseudonymized> SwapConversation(IReadOnlyList<SwapRequest> requests, Func<Marker, bool> inUseElsewhere)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(inUseElsewhere);
        foreach (var request in requests)
        {
            Check(request ?? throw new ArgumentException("A request of the conversation is missing.", nameof(requests)), nameof(requests));
        }

        return Swapped(requests, inUseElsewhere);
    }

    private static void Check(SwapRequest request, string parameter)
    {
        if (request.Map is { } map && map.ItemId != request.ItemId)
        {
            throw new ArgumentException("The swap takes no map but the one of its item.", parameter);
        }

        if (request.Occurrences.Any(occurrence => occurrence.Decided.Destination != Destination.Pseudonymize))
        {
            throw new PseudonymOfRemovedException();
        }
    }

    private List<Pseudonymized> Swapped(IReadOnlyList<SwapRequest> requests, Func<Marker, bool> inUseElsewhere)
    {
        var spans = requests.Select(request => Merged(request.Occurrences, request.Sanitized)).ToList();
        var markers = conversation(inUseElsewhere, Known(requests));
        return [.. requests.Select((request, index) => Written(request, spans[index], markers))];
    }

    private static Dictionary<Referent, Marker> Known(IEnumerable<SwapRequest> requests)
    {
        var known = new Dictionary<Referent, Marker>();
        foreach (var entry in requests.SelectMany(request => request.Map?.Entries ?? []))
        {
            _ = known.TryAdd(entry.Referent, entry.Marker);
        }

        return known;
    }

    private List<(int Start, int End)> Addresses(string text) => [.. AddressStretches.Find(IdentifierPoints.Of(Boundaries.CodePoints(text)))];

    /// <summary>The span of an occurrence, stretched on both sides over each address it touches; ending where one starts is not to touch it.</summary>
    private static (int Start, int End) Whole(Occurrence found, List<(int Start, int End)> addresses)
    {
        var touched = addresses.FindAll(address => address.Start < found.End && found.Start < address.End);
        return (touched.Select(address => address.Start).Append(found.Start).Min(), touched.Select(address => address.End).Append(found.End).Max());
    }

    private List<Span> Merged(IReadOnlyList<ReferredOccurrence> occurrences, string text)
    {
        var length = Boundaries.CodePointCount(text);
        var addresses = Addresses(text);
        var merged = new List<Span>(occurrences.Count);
        foreach (var occurrence in occurrences.OrderBy(occurrence => occurrence.Decided.Occurrence.Start).ThenByDescending(occurrence => occurrence.Decided.Occurrence.End))
        {
            var found = occurrence.Decided.Occurrence;
            if (found.Start < 0 || found.End <= found.Start || found.End > length)
            {
                throw new ArgumentException("An occurrence falls outside the text.", nameof(occurrences));
            }

            var kind = MarkerKinds.Of(found.Kind) ?? throw new ArgumentException("An occurrence names nothing a marker stands for.", nameof(occurrences));
            var (start, end) = Whole(found, addresses);
            if (merged.Count > 0 && start < merged[^1].End)
            {
                merged[^1] = merged[^1] with { End = Math.Max(merged[^1].End, end) };
                continue;
            }

            merged.Add(new Span(start, end, kind, occurrence.Referent));
        }

        return merged;
    }

    private Pseudonymized Written(SwapRequest request, IReadOnlyCollection<Span> spans, ConversationMarkers markers)
    {
        var text = request.Sanitized;
        var written = new StringBuilder(text.Length);
        var entries = new List<MapEntry>(spans.Count + 1);
        if (request.Author is { } author)
        {
            entries.Add(new MapEntry(Referent.Author(author), markers.Of(Referent.Author(author), MarkerKind.Person), author));
        }

        var at = 0;
        foreach (var span in spans)
        {
            var marker = markers.Of(span.Referent, span.Kind);
            var entry = new MapEntry(span.Referent, marker, Boundaries.Span(text, span.Start, span.End));
            if (!entries.Contains(entry))
            {
                entries.Add(entry);
            }

            _ = written.Append(Boundaries.Span(text, at, span.Start)).Append(marker.Text);
            at = span.End;
        }

        _ = written.Append(Boundaries.Span(text, at, Boundaries.CodePointCount(text)));
        return new Pseudonymized(written.ToString(), entries);
    }

    private sealed record Span(int Start, int End, MarkerKind Kind, Referent Referent);
}
