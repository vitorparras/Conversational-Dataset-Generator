namespace Core.Persistence.Custody;

public sealed partial record CustodyEvent
{
    private const int MaxMotive = 63;
    private const int VersionLength = 64;

    /// <summary>The event of a batch of ingestion opened by a person, who must be active; the item is the batch, and nothing of what it will hold travels in the event.</summary>
    /// <param name="personId">The person who opened the batch.</param>
    /// <param name="batchId">The identifier the batch took.</param>
    public static CustodyEvent BatchOpened(long personId, long batchId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.IngestionBatch, batchId), CustodyStep.BatchOpened, CustodyReason.AdministrativeAct);
    }

    /// <summary>The event of a batch accepted, by a person or by the system; the item is the batch, and the event has no reference.</summary>
    /// <param name="author">Who accepted the batch.</param>
    /// <param name="batchId">The batch.</param>
    public static CustodyEvent BatchAccepted(CustodyAuthor author, long batchId)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        return new CustodyEvent(author, new CustodyItem(CustodyItemKind.IngestionBatch, batchId), CustodyStep.BatchClosed, CustodyReason.BatchAccepted);
    }

    /// <summary>The event of a batch rejected, by a person or by the system; the item is the batch and the reference is the motive, a name in snake_case and never free text.</summary>
    /// <param name="author">Who rejected the batch.</param>
    /// <param name="batchId">The batch.</param>
    /// <param name="motive">The motive of the rejection; see <see cref="IsBatchMotive" />.</param>
    public static CustodyEvent BatchRejected(CustodyAuthor author, long batchId, string motive)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        return IsBatchMotive(motive)
            ? new CustodyEvent(author, new CustodyItem(CustodyItemKind.IngestionBatch, batchId), CustodyStep.BatchClosed, CustodyReason.BatchRejected) { Reference = motive }
            : throw new ArgumentException("The motive of a rejection is a name of lowercase letters, digits and underscores, starting with a letter, up to 63 characters.", nameof(motive));
    }

    /// <summary>The event of the draw of the sample of a batch, by the person who asks for the review; the item is the batch, and the event has no reference.</summary>
    /// <param name="personId">The person who asks for the review.</param>
    /// <param name="batchId">The batch.</param>
    public static CustodyEvent BatchSampled(long personId, long batchId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.IngestionBatch, batchId), CustodyStep.BatchSampled, CustodyReason.AdministrativeAct);
    }

    /// <summary>The event of the review of the sample of a batch, by the person who reviewed it; the item is the batch,
    /// the reason says whether personal data not treated was found, and the event has no reference.</summary>
    /// <param name="personId">The person who reviewed the sample.</param>
    /// <param name="batchId">The batch.</param>
    /// <param name="found">Whether the review found personal data not treated.</param>
    public static CustodyEvent BatchReviewed(long personId, long batchId, bool found)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        var reason = found ? CustodyReason.ReviewFound : CustodyReason.ReviewClean;
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.IngestionBatch, batchId), CustodyStep.BatchReviewed, reason);
    }

    /// <summary>The event of the review of the sample of a batch that stopped at an item without the pseudonymized text, by the person who reviewed it; the item is the batch, and the
    /// event has no reference. It tells no personal data found.</summary>
    /// <param name="personId">The person who reviewed the sample.</param>
    /// <param name="batchId">The batch.</param>
    public static CustodyEvent BatchReviewRefused(long personId, long batchId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.IngestionBatch, batchId), CustodyStep.BatchReviewed, CustodyReason.ReviewRefused);
    }

    /// <summary>The event of the review of the sample of a batch that stopped at a withheld item, by the person who reviewed it; the item is the batch, and the event has no reference. It
    /// tells neither personal data found nor an item without the text.</summary>
    /// <param name="personId">The person who reviewed the sample.</param>
    /// <param name="batchId">The batch.</param>
    public static CustodyEvent BatchReviewWithheld(long personId, long batchId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.IngestionBatch, batchId), CustodyStep.BatchReviewed, CustodyReason.ReviewWithheld);
    }

    /// <summary>The event of the sanitization of the items of a batch, by whoever submitted them; the item is the batch and the reference the version of the list of steps.</summary>
    /// <param name="author">Who submitted the items.</param>
    /// <param name="batchId">The batch.</param>
    /// <param name="version">The version of the list of steps: 64 lowercase hexadecimal digits.</param>
    public static CustodyEvent BatchSanitized(CustodyAuthor author, long batchId, string version)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        return version is { Length: VersionLength } && version.All(char.IsAsciiHexDigitLower)
            ? new CustodyEvent(author, new CustodyItem(CustodyItemKind.IngestionBatch, batchId), CustodyStep.BatchSanitized, CustodyReason.AdministrativeAct) { Reference = version }
            : throw new ArgumentException("The version of the steps is 64 lowercase hexadecimal digits.", nameof(version));
    }

    /// <summary>The event of the pseudonymization of the items of a batch, written in the transaction that accepts it, by who accepts it; the item is the batch, with no reference.</summary>
    /// <param name="author">Who accepts the batch.</param>
    /// <param name="batchId">The batch.</param>
    public static CustodyEvent BatchPseudonymized(CustodyAuthor author, long batchId)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchId);
        return new CustodyEvent(author, new CustodyItem(CustodyItemKind.IngestionBatch, batchId), CustodyStep.BatchPseudonymized, CustodyReason.AdministrativeAct);
    }

    /// <summary>Whether the text is a motive the database takes: a lowercase letter, then lowercase letters, digits and underscores, up to 63 characters in all.</summary>
    /// <param name="motive">The text to judge.</param>
    public static bool IsBatchMotive(string? motive) =>
        motive is { Length: > 0 and <= MaxMotive } && char.IsAsciiLetterLower(motive[0])
        && motive.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_');
}
