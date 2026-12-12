using Core.Boundary.Contracts;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// A recognizer of the tests that finds the words of its table in each text, with the kind and the group the table gives them, and gives each author the group the table names, or one no
/// word uses. The table may change between the submission and the rerun, as the answer of the service may, and the recognizer counts how many times it was asked.
/// </summary>
internal sealed class GroupTableRecognizer : IRecognizer
{
    private int calls;

    /// <summary>The words found, each in every text or in the text of its position alone.</summary>
    internal List<Word> Words { get; } = [];

    /// <summary>The group of an author; an author not here gets a group of its own.</summary>
    internal Dictionary<string, int> Authors { get; } = new(StringComparer.Ordinal);

    /// <summary>The version of the model the answers give; none by default, and it may change between the submission and the rerun.</summary>
    internal string? ModelVersion { get; set; }

    /// <summary>Whether the service is down, refusing the connection.</summary>
    internal bool Down { get; set; }

    /// <summary>How many times the recognizer was asked.</summary>
    internal int Calls => Volatile.Read(ref calls);

    internal void Forget() => Interlocked.Exchange(ref calls, 0);

    /// <summary>Gives the word another group from now on, as a service that answers otherwise.</summary>
    internal void Regroup(string value, int group)
    {
        var at = Words.FindIndex(word => string.Equals(word.Value, value, StringComparison.Ordinal));
        Words[at] = Words[at] with { Group = group };
    }

    public Task<RecognitionOutcome> RecognizeAsync(AnalysisRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = Interlocked.Increment(ref calls);
        Occurrence[] found = [.. Found(null, request.Text).Select(hit => new Occurrence(hit.Start, hit.End, hit.Word.Kind, "PROPN", "nsubj"))];
        return Task.FromResult(Down ? RecognitionOutcome.Unavailable(UnavailabilityReason.ConnectionRefused) : RecognitionOutcome.Analyzed(new AnalysisResponse(found, ModelVersion)));
    }

    public Task<ItemRecognitionOutcome> RecognizeItemAsync(ItemAnalysisRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = Interlocked.Increment(ref calls);
        if (Down)
        {
            return Task.FromResult(ItemRecognitionOutcome.Unavailable(UnavailabilityReason.ConnectionRefused));
        }

        GroupedOccurrence[] found =
        [
            .. request.Texts.SelectMany((text, index) => Found(index, text.Text).Select(hit => new GroupedOccurrence(index, hit.Start, hit.End, hit.Word.Kind, "PROPN", "nsubj", hit.Word.Group))),
        ];
        var next = Words.Select(word => word.Group).Concat(Authors.Values).DefaultIfEmpty(0).Max() + 1;
        var authors = new List<AuthorGroup>();
        foreach (var author in request.Texts.Select(text => text.Author).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            authors.Add(new AuthorGroup(author, Authors.TryGetValue(author, out var group) ? group : next++));
        }

        return Task.FromResult(ItemRecognitionOutcome.Analyzed(new ItemAnalysisResponse(found, authors, ModelVersion)));
    }

    private IEnumerable<(Word Word, int Start, int End)> Found(int? text, string value)
    {
        foreach (var word in Words.Where(word => word.Text is null || text is null || word.Text == text))
        {
            var (index, nth) = (value.IndexOf(word.Value, StringComparison.Ordinal), 0);
            while (index >= 0)
            {
                if (word.Nth is null || word.Nth == nth)
                {
                    yield return (word, Points(value, index), Points(value, index + word.Value.Length));
                }

                (index, nth) = (value.IndexOf(word.Value, index + word.Value.Length, StringComparison.Ordinal), nth + 1);
            }
        }
    }

    /// <summary>The offset in code points, as the contract counts them.</summary>
    private static int Points(string value, int index) => value[..index].EnumerateRunes().Count();

    /// <summary>A word the recognizer finds, of a kind, in a group, in every text or in the text of the position given alone, each time it appears or only the nth time.</summary>
    internal sealed record Word(string Value, string Kind, int Group, int? Text = null, int? Nth = null);
}
