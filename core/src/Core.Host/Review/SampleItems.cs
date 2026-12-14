using Core.Host.Screens;
using Core.Persistence.Content.Reading;
using Core.Persistence.Ingestion;

namespace Core.Host.Review;

/// <summary>The items of the sample as the screen shows them: open batch, each text read through the door that records it; decided batch, no text is read again.</summary>
internal static class SampleItems
{
    private const string Decided = "O texto deste item não é mais mostrado: o lote já foi decidido.";

    /// <summary>
    /// The items of the open batch, one reading each, in the order of the draw, an item without the pseudonymized text or withheld with no text at all; null when any text could not be
    /// read, since a sample shown in part would be reviewed in part, and then whether it was for want of a grant in force, which the reviewer is told.
    /// </summary>
    internal static async Task<(List<SampleReviewScreen.Item>? Items, bool WithoutGrant)> OpenAsync(
        SampleTextReader reader, long batch, int domain, long readerId, BatchReview held, CancellationToken cancellationToken)
    {
        var items = new List<SampleReviewScreen.Item>();
        foreach (var (id, index) in held.Sample!.Select((id, index) => (id, index)))
        {
            var read = await reader.ReadAsync(new SampleReading(domain, batch, id, readerId), cancellationToken).ConfigureAwait(false);
            if (read.Outcome is not (ContentReadOutcome.Read or ContentReadOutcome.Empty or ContentReadOutcome.Withheld))
            {
                return (null, read.Outcome == ContentReadOutcome.WithoutGrant);
            }

            items.Add(new SampleReviewScreen.Item(index + 1, read.Outcome == ContentReadOutcome.Read ? read.Text! : null, index + 1 <= held.ReviewedPosition)
            {
                Withheld = read.Outcome == ContentReadOutcome.Withheld,
            });
        }

        return (items, false);
    }

    /// <summary>The items of a batch already decided: their places and how far the review went, and none of the text.</summary>
    internal static List<SampleReviewScreen.Item> Closed(BatchReview held) =>
        [.. held.Sample!.Select((_, index) => new SampleReviewScreen.Item(index + 1, Decided, held.State == BatchState.Accepted || index + 1 <= held.ReviewedPosition))];
}
