using System.Security.Cryptography;
using System.Text;
using Core.Boundary.Contracts;
using Core.Ingestion.Pseudonymizing;
using Core.Ingestion.Sanitizing;
using Core.Persistence.Content.Rerun;

namespace Core.Host.Submissions;

/// <summary>
/// The answer of the rerun for a held item (issue 102, F3). An item stored before the coreference gets its first pseudonymized text: the service gives only the groups of the raw text,
/// asked with the texts of its batch and with no author, which the item does not keep, so that the batch improves the groups within its message alone. The service is asked once for a
/// batch, before the transaction of the item, and its answer serves every item of the batch while its texts stay the same. An occurrence held with no pair in the answer refuses the item
/// with the reason, and a service that does not answer spends a try of it. Every other item is rerun as before.
/// </summary>
internal sealed class RerunAnswers
{
    /// <summary>How many batches the answers are kept for before they are let go.</summary>
    internal const int Remembered = 16;

    private readonly Dictionary<string, IReadOnlyList<GroupedOccurrence>> asked = new(StringComparer.Ordinal);

    /// <summary>The answer for the item, asking the service only for an item given the texts of its batch, which holds no map and whose destinations were decided.</summary>
    /// <param name="work">The rerun of the steps in force and the swap.</param>
    /// <param name="recognizer">The recognizer at the boundary, asked only for such an item.</param>
    /// <param name="held">What the item holds, with the raw texts of its batch when it holds no map.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    internal static async Task<RerunAnswer> OfAsync((SanitizationRerun Steps, PseudonymSwap Swap) work, Func<IRecognizer> recognizer, RerunSource held, CancellationToken cancellationToken) =>
        (await new RerunAnswers().PreparedAsync(work, recognizer, held, cancellationToken).ConfigureAwait(false))(held);

    /// <summary>
    /// The answer for the item as it is read again in the transaction, prepared before it: the service is asked here, once for a batch whose texts it was not asked for, and never by the
    /// answer.
    /// </summary>
    /// <param name="work">The rerun of the steps in force and the swap.</param>
    /// <param name="recognizer">The recognizer at the boundary, asked only for such an item.</param>
    /// <param name="held">What the item holds, with the raw texts of its batch when it holds no map.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    internal Task<Func<RerunSource, RerunAnswer>> PreparedAsync(
        (SanitizationRerun Steps, PseudonymSwap Swap) work, Func<IRecognizer> recognizer, RerunSource held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recognizer);
        ArgumentNullException.ThrowIfNull(held);
        return PreparingAsync(work, recognizer, held, cancellationToken);
    }

    private async Task<Func<RerunSource, RerunAnswer>> PreparingAsync(
        (SanitizationRerun Steps, PseudonymSwap Swap) work, Func<IRecognizer> recognizer, RerunSource held, CancellationToken cancellationToken)
    {
        if (held.Batch is not { } batch || DecidedItemTexts.Held(held) is not { } stored)
        {
            return again => RerunAnswer.Of(DecidedItemTexts.Rerun(work.Steps, work.Swap, again));
        }

        if (await GroupsAsync(recognizer, batch, cancellationToken).ConfigureAwait(false) is not { } groups)
        {
            return _ => RerunAnswer.Unanswered;
        }

        return again => OccurrencePairing.Paired(stored, groups, again.Position) is { } paired
            ? RerunAnswer.Of(DecidedItemTexts.First(work.Steps, work.Swap, again, paired))
            : new RerunAnswer(null, RerunRefusal.PseudonymWithoutPair);
    }

    /// <summary>The groups the service gave for the texts of the batch, asked now when it was not asked for them; none when it did not answer, which is asked again the next time.</summary>
    private async Task<IReadOnlyList<GroupedOccurrence>?> GroupsAsync(Func<IRecognizer> recognizer, IReadOnlyList<string> batch, CancellationToken cancellationToken)
    {
        var key = KeyOf(batch);
        if (asked.TryGetValue(key, out var known))
        {
            return known;
        }

        var request = new ItemAnalysisRequest([.. batch.Select(text => new ItemText(text, null))], SubmissionAnalysis.Language, Guid.NewGuid().ToString(), ContractVersion.Current);
        if ((await recognizer().RecognizeItemAsync(request, cancellationToken).ConfigureAwait(false)).Response is not { } response)
        {
            return null;
        }

        if (asked.Count >= Remembered)
        {
            asked.Clear();
        }

        asked[key] = response.Occurrences;
        return response.Occurrences;
    }

    /// <summary>The digest of the texts of the batch, each after its length, so that the answers kept hold no text.</summary>
    private static string KeyOf(IReadOnlyList<string> batch)
    {
        var joined = new StringBuilder();
        foreach (var text in batch)
        {
            _ = joined.Append(text.Length).Append(':').Append(text);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined.ToString())));
    }
}
