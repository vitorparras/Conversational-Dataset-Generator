using System.Globalization;
using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Custody.Verification;

namespace Core.Persistence.Custody;

/// <summary>One event to add to the chain: who, about which item, which step and which reason, and the earlier event it corrects when it is a correction.</summary>
public sealed record CustodyEvent
{
    private const int FirstRotation = 2;
    private const long RehearsalMask = 255;
    private const int MaxMotive = 63;
    private const int VersionLength = 64;

    private CustodyEvent(CustodyAuthor author, CustodyItem item, CustodyStep step, CustodyReason reason)
    {
        Author = author;
        Item = item;
        Step = step;
        Reason = reason;
    }

    /// <summary>Who did it.</summary>
    public CustodyAuthor Author { get; }

    /// <summary>What it was about.</summary>
    public CustodyItem Item { get; }

    /// <summary>The step recorded.</summary>
    public CustodyStep Step { get; }

    /// <summary>Why.</summary>
    public CustodyReason Reason { get; }

    /// <summary>The sequence of the event this one corrects; null when it corrects none.</summary>
    public long? Corrects { get; private init; }

    /// <summary>The protocol outside the system that asked for what the event records; only an emptying, or the refusal of one, carries it.</summary>
    public string? Reference { get; private init; }

    /// <summary>An event that records a step; the correction of an event has its own constructor.</summary>
    /// <param name="author">Who did it.</param>
    /// <param name="item">What it was about.</param>
    /// <param name="step">Any step but <see cref="CustodyStep.Correction" /> and <see cref="CustodyStep.VerifyChain" />.</param>
    /// <param name="reason">Why.</param>
    public static CustodyEvent Of(CustodyAuthor author, CustodyItem item, CustodyStep step, CustodyReason reason)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(item);
        return EventsOfTheirOwn.Has(step)
            ? throw new ArgumentException(EventsOfTheirOwn.Message, nameof(step))
            : new CustodyEvent(author, item, step, reason);
    }

    /// <summary>The event of an item emptied: a person did it, for one of the two reasons an emptying may be asked for, and the protocol that asked is the reference.</summary>
    /// <param name="author">The person who emptied; the system cannot.</param>
    /// <param name="itemId">The item of the content that was emptied.</param>
    /// <param name="reason">Either <see cref="CustodyReason.RemovalRequestedBySubject" /> or <see cref="CustodyReason.ContractRequirement" />.</param>
    /// <param name="reference">The number of the protocol outside the system; see <see cref="Reference" />.</param>
    public static CustodyEvent Emptied(CustodyAuthor author, long itemId, CustodyReason reason, string reference)
    {
        ArgumentNullException.ThrowIfNull(author);
        return reason is CustodyReason.RemovalRequestedBySubject or CustodyReason.ContractRequirement && author.PersonId is not null
            ? WithReference(new CustodyEvent(author, EmptyingItem(itemId), CustodyStep.ItemEmptied, reason), reference)
            : throw new ArgumentException("An emptying is done by a person, for the request of the subject or for a requirement of the contract.", nameof(reason));
    }

    /// <summary>The event of an emptying that was refused, about the same item, with the reason it was refused for.</summary>
    /// <param name="author">Who tried to empty.</param>
    /// <param name="itemId">The item of the content that stays as it was.</param>
    /// <param name="reason">Either <see cref="CustodyReason.AuthorWithoutFunction" /> or <see cref="CustodyReason.ItemAlreadyEmptied" />.</param>
    /// <param name="reference">The number of the protocol outside the system that asked.</param>
    public static CustodyEvent EmptyingRefused(CustodyAuthor author, long itemId, CustodyReason reason, string reference)
    {
        ArgumentNullException.ThrowIfNull(author);
        return reason is CustodyReason.AuthorWithoutFunction or CustodyReason.ItemAlreadyEmptied
            ? WithReference(new CustodyEvent(author, EmptyingItem(itemId), CustodyStep.ItemEmptyingRefused, reason), reference)
            : throw new ArgumentException("An emptying is refused because its author does not hold the function or because the item was emptied already.", nameof(reason));
    }

    internal static CustodyEvent OwnerWindowOpened(int to, string reference) =>
        new(CustodyAuthor.System, new CustodyItem(CustodyItemKind.CustodyChain, to), CustodyStep.OwnerWindowOpened, CustodyReason.AdministrativeAct) { Reference = reference };

    internal static CustodyEvent OwnerWindowClosed(long missing, string reference)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(missing);
        var reason = missing == 0 ? CustodyReason.VerificationPassed : CustodyReason.VerificationFailed;
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.CustodyChain, missing), CustodyStep.OwnerWindowClosed, reason) { Reference = reference };
    }

    internal static CustodyEvent Restored(long rows, bool held, string reference)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        var reason = held ? CustodyReason.VerificationPassed : CustodyReason.VerificationFailed;
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.CustodyChain, rows), CustodyStep.Restored, reason) { Reference = reference };
    }

    private static CustodyItem EmptyingItem(long itemId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(itemId);
        return new CustodyItem(CustodyItemKind.ItemText, itemId);
    }

    private static CustodyEvent WithReference(CustodyEvent custodyEvent, string reference) =>
        ProtocolReference.IsValid(reference)
            ? custodyEvent with { Reference = reference }
            : throw new ArgumentException("The reference is a protocol number of letters, digits and . _ / - only, up to 64 characters.", nameof(reference));

    /// <summary>
    /// The event that records the verdict of a verification of the chain, written by the system: the item is the chain, its id is the number of events the verification read,
    /// and, when the verification failed, the event it points at is the first inconsistent one.
    /// </summary>
    /// <param name="eventsRead">How many events the verification read.</param>
    /// <param name="firstInconsistent">The sequence of the first inconsistent event; null when the chain held.</param>
    public static CustodyEvent Verification(long eventsRead, long? firstInconsistent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(eventsRead);
        if (firstInconsistent is { } sequence)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sequence);
        }

        var reason = firstInconsistent is null ? CustodyReason.VerificationPassed : CustodyReason.VerificationFailed;
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.CustodyChain, eventsRead), CustodyStep.VerifyChain, reason) { Corrects = firstInconsistent };
    }

    /// <summary>
    /// The event of a verification of the chain that someone asked for: the same verdict as <see cref="Verification(long, long?)" />, still written by the system as the chain requires of the step,
    /// with the id of whoever asked in the reference, so that the history of the verifications says who asked.
    /// </summary>
    /// <param name="eventsRead">How many events the verification read.</param>
    /// <param name="firstInconsistent">The sequence of the first inconsistent event; null when the chain held.</param>
    /// <param name="requestedBy">The id of whoever asked.</param>
    public static CustodyEvent Verification(long eventsRead, long? firstInconsistent, long requestedBy) =>
        Verification(eventsRead, firstInconsistent) with { Reference = RequesterReference.Of(requestedBy) };

    /// <summary>The event of a verification whose links held and whose seal, of this installation, did not: a failure that points at no event, with the motive after who asked.</summary>
    internal static CustodyEvent SealFailed(long eventsRead, SealOutcome motive, long? requestedBy) =>
        new(CustodyAuthor.System, new CustodyItem(CustodyItemKind.CustodyChain, eventsRead), CustodyStep.VerifyChain, CustodyReason.VerificationFailed)
        {
            Reference = SealFailureReference.Of(RequesterReference.Of(requestedBy), motive),
        };

    /// <summary>The event of a rotation of the epoch, written by the system: the keys of the content were wrapped again under the epoch given.</summary>
    /// <param name="epoch">The number of the epoch the keys are wrapped under now.</param>
    public static CustodyEvent EpochRotated(int epoch)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(epoch);
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.ContentEpoch, epoch), CustodyStep.EpochRotated, CustodyReason.AdministrativeAct);
    }

    /// <summary>The event of a domain created, written by the system: the item is the domain, by its number, and the name of the domain is not in the event.</summary>
    /// <param name="domainId">The identifier the domain took in the registry.</param>
    public static CustodyEvent DomainCreated(int domainId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.DomainCreated, CustodyReason.AdministrativeAct);
    }

    /// <summary>
    /// The event of a grant of a domain, by the system for the command or by the person who granted through the screen: the item is the grant, by its number, and the reference
    /// the term the person took; the purpose never.
    /// </summary>
    /// <param name="author">The system, or the person who granted.</param>
    /// <param name="grantId">The identifier the grant took.</param>
    /// <param name="termReference">The reference to the term; see <see cref="Reference" />.</param>
    internal static CustodyEvent DomainGranted(CustodyAuthor author, long grantId, string termReference)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(grantId);
        return WithReference(new CustodyEvent(author, new CustodyItem(CustodyItemKind.DomainGrant, grantId), CustodyStep.DomainGranted, CustodyReason.AdministrativeAct), termReference);
    }

    /// <summary>The same reading, naming the grant it happened under, which holds the purpose: the reference is <c>concessao/</c> and the number of the grant.</summary>
    /// <param name="grantId">The identifier of the grant valid when the person read.</param>
    internal CustodyEvent UnderGrant(long grantId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(grantId);
        return this with { Reference = string.Create(CultureInfo.InvariantCulture, $"concessao/{grantId}") };
    }

    /// <summary>The event of the revocation of a grant, by the system for the command or by the person who revoked through the screen: the item is the grant revoked, with no reference.</summary>
    /// <param name="author">The system, or the person who revoked.</param>
    /// <param name="grantId">The identifier of the grant revoked.</param>
    internal static CustodyEvent DomainGrantRevoked(CustodyAuthor author, long grantId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(grantId);
        return new CustodyEvent(author, new CustodyItem(CustodyItemKind.DomainGrant, grantId), CustodyStep.DomainGrantRevoked, CustodyReason.AdministrativeAct);
    }

    /// <summary>The event of a domain that passed to write under the next generation of its labels, by the system; the reference is the generation, as <c>v2</c>.</summary>
    public static CustodyEvent DomainLabelRotated(int domainId, int version)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentOutOfRangeException.ThrowIfLessThan(version, FirstRotation);
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.DomainLabelRotated, CustodyReason.AdministrativeAct) { Reference = $"v{version}" };
    }

    /// <summary>The event of a label revoked, by the system; the item is the domain and the reference is the label, which names the purpose, the domain and the generation and nothing else.</summary>
    /// <param name="domainId">The domain the label belongs to.</param>
    /// <param name="label">The text of the label revoked.</param>
    public static CustodyEvent DomainLabelRevoked(int domainId, string label)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentException.ThrowIfNullOrEmpty(label);
        return WithReference(new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.DomainLabelRevoked, CustodyReason.AdministrativeAct), label);
    }

    /// <summary>The event of a seal recorded: the item is the chain, its id is the sequence of the event sealed, and the digest of that event is read from the chain and is not in this one.</summary>
    /// <param name="author">The system, or the person who confirmed the record.</param>
    /// <param name="sealedSequence">The sequence of the last event the seal covers, which is also the number of events it counts; 0 for a chain with none.</param>
    public static CustodyEvent SealRecorded(CustodyAuthor author, long sealedSequence)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentOutOfRangeException.ThrowIfNegative(sealedSequence);
        return new CustodyEvent(author, new CustodyItem(CustodyItemKind.CustodyChain, sealedSequence), CustodyStep.SealRecorded, CustodyReason.AdministrativeAct);
    }

    /// <summary>As <see cref="SealRecorded" />, for a seal that already left the control of the database: the one the system sent out carries the mark of it, and the one a person kept needs none.</summary>
    /// <param name="author">The system, which sent the seal, or the person who confirmed keeping it.</param>
    /// <param name="sealedSequence">The sequence of the last event the seal covers.</param>
    internal static CustodyEvent SealTakenOut(CustodyAuthor author, long sealedSequence)
    {
        var recorded = SealRecorded(author, sealedSequence);
        return author == CustodyAuthor.System ? WithReference(recorded, "sent") : recorded;
    }

    /// <summary>An attempt to sign in that was accepted: the person is the author and the item is the attempt.</summary>
    public static CustodyEvent SignInAccepted(long personId, long attemptId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attemptId);
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.SignInAttempt, attemptId), CustodyStep.SignInAccepted, CustodyReason.CredentialsAccepted);
    }

    /// <summary>An attempt to sign in that was refused: the author is the person only for a wrong password (<paramref name="personId"/>), and the system for any other reason.</summary>
    public static CustodyEvent SignInRefused(long? personId, CustodyReason reason, long attemptId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attemptId);
        return RefusalAuthor(personId, reason) is { } author
            ? new CustodyEvent(author, new CustodyItem(CustodyItemKind.SignInAttempt, attemptId), CustodyStep.SignInRefused, reason)
            : throw new ArgumentException("An entry is refused for a wrong password, of a person, or for a name nobody goes by, of nobody.", nameof(reason));
    }

    private static CustodyAuthor? RefusalAuthor(long? personId, CustodyReason reason)
    {
        if (reason == CustodyReason.PasswordWrong && personId is { } person)
        {
            return CustodyAuthor.Person(person);
        }

        return reason == CustodyReason.AccountNotRecognized && personId is null ? CustodyAuthor.System : null;
    }

    /// <summary>
    /// The event of the loss of a key declared by whoever operates, written by the system: the item is the master key, its id is what was tried (the sum of <see cref="KeyLossAttempts" />),
    /// and the reference is the scope. There is no way back: what was sealed under the scope stays unreadable.
    /// </summary>
    /// <param name="scope">The whole master key, or one label.</param>
    /// <param name="attempts">What was tried to recover it; at least one.</param>
    public static CustodyEvent KeyLossDeclared(KeyLossScope scope, KeyLossAttempts attempts)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero((int)attempts);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)attempts, (int)KeyLossAttempts.All);
        return WithReference(
            new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.MasterKey, (long)attempts), CustodyStep.KeyLossDeclared, CustodyReason.AdministrativeAct),
            scope.Text);
    }

    /// <summary>
    /// The recovery rehearsed and checked, by the system: the item is the master key, its id the top sequence of the copy opened, the reference the digest of the receipt (once, 0033).
    /// </summary>
    /// <param name="topSequence">The sequence of the last event of the copy, which the chain of the production holds too.</param>
    /// <param name="receiptDigest">The digest of the receipt, as <c>RecoveryReceipt.Digest</c> gives it.</param>
    public static CustodyEvent RecoveryRehearsed(long topSequence, string receiptDigest)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(topSequence);
        var rehearsed = new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.MasterKey, topSequence), CustodyStep.RecoveryTested, CustodyReason.AdministrativeAct);
        return WithReference(rehearsed, receiptDigest);
    }

    /// <summary>The event that records the verdict of a conference of the guarantees of the server, by the system: the item is the chain and its id is the mask of the guarantees missing.</summary>
    /// <param name="missing">The mask of the guarantees missing, between 0 (every one held) and 63.</param>
    public static CustodyEvent GuaranteesVerified(long missing)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(missing);
        var reason = missing == 0 ? CustodyReason.VerificationPassed : CustodyReason.VerificationFailed;
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.CustodyChain, missing), CustodyStep.VerifyGuarantees, reason);
    }

    /// <summary>The event of the result of a rehearsal of a restore, by the system: the item is the chain, its id is the mask of what did not hold, and the reference names it.</summary>
    /// <param name="findings">The mask of what did not hold, between 0 (everything held) and 255.</param>
    /// <param name="names">The names of what did not hold, letters apart by a dot; <c>held</c> for none.</param>
    public static CustodyEvent RestoreRehearsed(long findings, string names)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(findings);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(findings, RehearsalMask);
        var reason = findings == 0 ? CustodyReason.VerificationPassed : CustodyReason.VerificationFailed;
        return WithReference(new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.CustodyChain, findings), CustodyStep.RestoreRehearsed, reason), names);
    }

    /// <summary>A new event that corrects an earlier one, which stays in the sequence as it was.</summary>
    /// <param name="author">Who corrects.</param>
    /// <param name="item">What the corrected event was about.</param>
    /// <param name="corrected">The sequence of the event corrected.</param>
    public static CustodyEvent Correction(CustodyAuthor author, CustodyItem item, long corrected)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(corrected);
        return new CustodyEvent(author, item, CustodyStep.Correction, CustodyReason.CorrectionOfRecord) { Corrects = corrected };
    }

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

    /// <summary>The event of a change of configuration submitted by a person; the item is the submission, and neither the key nor the value travels in the event.</summary>
    /// <param name="personId">The person who submitted the change.</param>
    /// <param name="changeId">The identifier the submission took.</param>
    public static CustodyEvent ConfigurationSubmitted(long personId, long changeId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(changeId);
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ConfigurationChange, changeId), CustodyStep.ConfigurationSubmitted, CustodyReason.AdministrativeAct);
    }

    /// <summary>The event of the decision on a change of configuration, by a person other than the one who submitted; the item is the submission and the reference the sequence of its event.</summary>
    /// <param name="personId">The person who decided.</param>
    /// <param name="changeId">The submission decided.</param>
    /// <param name="submissionSequence">The sequence of the event of the submission.</param>
    /// <param name="approved">Whether the change was approved; refused otherwise.</param>
    public static CustodyEvent ConfigurationDecided(long personId, long changeId, long submissionSequence, bool approved)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(changeId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(submissionSequence);
        var step = approved ? CustodyStep.ConfigurationApproved : CustodyStep.ConfigurationRefused;
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ConfigurationChange, changeId), step, CustodyReason.AdministrativeAct)
        {
            Reference = submissionSequence.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>The event of the core having started with the value an approved change asked for: by the system, on the submission, with the sequence of the approval.</summary>
    /// <param name="changeId">The submission in force.</param>
    /// <param name="approvalSequence">The sequence of the event that approved it.</param>
    public static CustodyEvent ConfigurationInForce(long changeId, long approvalSequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(changeId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(approvalSequence);
        var item = new CustodyItem(CustodyItemKind.ConfigurationChange, changeId);
        return new CustodyEvent(CustodyAuthor.System, item, CustodyStep.ConfigurationInForce, CustodyReason.AdministrativeAct)
        {
            Reference = approvalSequence.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>The event of an approved change that will never be applied: by the system, on the submission, with the code of the reason and the sequence of the approval.</summary>
    /// <param name="changeId">The submission refused.</param>
    /// <param name="reasonCode">The code of the reason, in lower case and underscores.</param>
    /// <param name="approvalSequence">The sequence of the event that approved it.</param>
    public static CustodyEvent ConfigurationNotApplied(long changeId, string reasonCode, long approvalSequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(changeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(approvalSequence);
        var item = new CustodyItem(CustodyItemKind.ConfigurationChange, changeId);
        return new CustodyEvent(CustodyAuthor.System, item, CustodyStep.ConfigurationNotApplied, CustodyReason.AdministrativeAct)
        {
            Reference = reasonCode + "/" + approvalSequence.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// The event of a person who changed their own password: they are the author and the item, and the reference is how many of their other sessions the change ended, in digits.
    /// It holds the act and never any value of a password.
    /// </summary>
    /// <param name="personId">The person who changed their password.</param>
    /// <param name="sessionsEnded">How many other sessions of theirs the change ended; none is zero.</param>
    public static CustodyEvent PasswordChanged(long personId, int sessionsEnded)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentOutOfRangeException.ThrowIfNegative(sessionsEnded);
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Person, personId), CustodyStep.PasswordChanged, CustodyReason.AdministrativeAct)
        {
            Reference = sessionsEnded.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// The event of a reset of a password by a link of one use, by the person of the administration about the person whose password stops: the reference is how many sessions ended
    /// and the way the link goes, never the secret nor the address.
    /// </summary>
    /// <param name="authorId">The person of the administration who reset.</param>
    /// <param name="personId">The person whose password stops.</param>
    /// <param name="sessionsEnded">How many sessions of the person ended; none is zero.</param>
    /// <param name="via">The way the link goes, as the table of the links names it.</param>
    internal static CustodyEvent PasswordResetIssued(long authorId, long personId, int sessionsEnded, string via)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sessionsEnded);
        return new CustodyEvent(CustodyAuthor.Person(authorId), new CustodyItem(CustodyItemKind.Person, personId), CustodyStep.PasswordResetIssued, CustodyReason.AdministrativeAct)
        {
            Reference = "sessions/" + sessionsEnded.ToString(CultureInfo.InvariantCulture) + "/via/" + via,
        };
    }

    /// <summary>The event of a route that exists refused to the person of the session, about themselves: the reference is the template of the route without its keys, never the path asked.</summary>
    /// <param name="personId">The person of the session.</param>
    /// <param name="reason">Either <see cref="CustodyReason.RouteNotReached" /> or <see cref="CustodyReason.NoAccessDeclared" />.</param>
    /// <param name="routeTemplate">The template of the route, as routing declares it, such as <c>/lotes/{id:long}/revisao</c>.</param>
    public static CustodyEvent AccessRefused(long personId, CustodyReason reason, string routeTemplate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentException.ThrowIfNullOrWhiteSpace(routeTemplate);
        return reason is CustodyReason.RouteNotReached or CustodyReason.NoAccessDeclared
            ? new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Person, personId), CustodyStep.AccessRefused, reason)
            {
                Reference = string.Join('/', routeTemplate.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(KeyName)),
            }
            : throw new ArgumentException("A route is refused because it is not reached or because it declares no access.", nameof(reason));
    }

    /// <summary>The event of a reading of the counts of a domain, by the person who read, about the domain: the reference is the grant it happened under.</summary>
    /// <param name="personId">The person who read.</param>
    /// <param name="domainId">The domain whose counts were read.</param>
    /// <param name="grantId">The grant of the person in the domain, in force when the counts were read.</param>
    internal static CustodyEvent MetricsRead(long personId, int domainId, long grantId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(grantId);
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.MetricsRead, CustodyReason.CountsRead)
        {
            Reference = string.Create(CultureInfo.InvariantCulture, $"concessao/{grantId}"),
        };
    }

    /// <summary>The event of a reading of the measurements of a campaign, by the person who read, about the domain: the reference is the grant it happened under and the campaign.</summary>
    /// <param name="personId">The person who read.</param>
    /// <param name="domainId">The domain of the campaign.</param>
    /// <param name="grantId">The grant of the person in the domain, in force when the measurements were read.</param>
    /// <param name="campaignId">The campaign.</param>
    internal static CustodyEvent MeasurementsRead(long personId, int domainId, long grantId, long campaignId)
    {
        var read = MetricsRead(personId, domainId, grantId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(campaignId);
        return read with { Reference = string.Create(CultureInfo.InvariantCulture, $"{read.Reference}/campanha/{campaignId}") };
    }

    /// <summary>The event of the declaration of who answers for a keep of the custody, written by the system: the item is the declaration and the reference the role, never a name.</summary>
    /// <param name="custodianId">The identifier of the declaration.</param>
    /// <param name="role">The role, as the table of the custodians names it.</param>
    internal static CustodyEvent CustodianDeclared(long custodianId, string role)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(custodianId);
        return WithReference(new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Custodian, custodianId), CustodyStep.CustodianDeclared, CustodyReason.AdministrativeAct), role);
    }

    /// <summary>The event of an annotation, by the person who annotated: the item is the annotation, and nothing of what it says goes in the event.</summary>
    internal static CustodyEvent AnnotationRecorded(long personId, long annotationId) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Annotation, annotationId), CustodyStep.AnnotationRecorded, CustodyReason.AdministrativeAct);

    /// <summary>The event of a reading of an item by its spans, by the person who read: the item is the reading, and neither how many spans nor what they say goes in the event.</summary>
    internal static CustodyEvent ReadingRecorded(long personId, long readingId) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.SpanReading, readingId), CustodyStep.ReadingRecorded, CustodyReason.AdministrativeAct);

    /// <summary>The event of the assignment of items to a person, one for the whole act: by the person who opened the campaign or who assigned the item.</summary>
    /// <param name="author">Who assigned.</param>
    /// <param name="about">The item assigned, or the campaign whose draw assigned them.</param>
    /// <param name="personId">The person who annotates them.</param>
    internal static CustodyEvent AssignmentMade(CustodyAuthor author, CustodyItem about, long personId) =>
        new(author, about, CustodyStep.AssignmentMade, CustodyReason.AdministrativeAct) { Reference = PersonReference(personId) };

    /// <summary>The event of the removal of the assignments of a person, one for the whole act, as <see cref="AssignmentMade"/>.</summary>
    internal static CustodyEvent AssignmentRemoved(CustodyAuthor author, CustodyItem about, long personId) =>
        new(author, about, CustodyStep.AssignmentRemoved, CustodyReason.AdministrativeAct) { Reference = PersonReference(personId) };

    /// <summary>The event of a report of personal data, by the person who annotates: the item is the report and the reference the item of the text. The span and the motive never go in the event.</summary>
    internal static CustodyEvent ReportRecorded(long personId, long reportId, long itemId) => AboutReport(personId, reportId, itemId, CustodyStep.ReportRecorded);

    /// <summary>The event of a report found to be personal data, whose span was replaced, as <see cref="ReportRecorded"/>.</summary>
    internal static CustodyEvent ReportConfirmed(long personId, long reportId, long itemId) => AboutReport(personId, reportId, itemId, CustodyStep.ReportConfirmed);

    /// <summary>The event of a report found not to be personal data, by the person who curates the domain, as <see cref="ReportRecorded"/>.</summary>
    internal static CustodyEvent ReportRejected(long personId, long reportId, long itemId) => AboutReport(personId, reportId, itemId, CustodyStep.ReportRejected);

    /// <summary>The event of a request of the rerun of the sanitization, by the person who asked; the item is the request and the reference the version it reruns to.</summary>
    internal static CustodyEvent SanitizationRerun(long personId, long rerunId, string version) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.SanitizationRerun, rerunId), CustodyStep.SanitizationRerun, CustodyReason.AdministrativeAct)
        {
            Reference = version,
        };

    /// <summary>The event of the conclusion of the rerun of an item, by the system; the reason is the result and the reference the version the request reruns to.</summary>
    internal static CustodyEvent ItemResanitized(long itemId, CustodyReason result, string version) =>
        new(CustodyAuthor.System, new CustodyItem(CustodyItemKind.ItemText, itemId), CustodyStep.ItemResanitized, result) { Reference = version };

    /// <summary>The event of the access of the clearance to the item it clears, by the system, in the transaction that writes the item and clears it; there is no reference.</summary>
    internal static CustodyEvent ItemCleared(long itemId) =>
        new(CustodyAuthor.System, new CustodyItem(CustodyItemKind.ItemText, itemId), CustodyStep.ItemCleared, CustodyReason.ContentRead);

    /// <summary>The event of a request to reverse a marker, by who asked; the item is the request and the reference the marker. Why and for what never go in the event.</summary>
    internal static CustodyEvent ReversalRequested(long personId, long requestId, string marker) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ReversalRequest, requestId), CustodyStep.ReversalRequested, CustodyReason.AdministrativeAct)
        {
            Reference = marker,
        };

    /// <summary>
    /// The refusal of a request to reverse one marker in one item, by who asked; the item is the item and the reference the marker. The reason is
    /// <see cref="CustodyReason.ReversalFunction"/> when who asked holds no function of the curation, <see cref="CustodyReason.ReversalScope"/> when the item holds no such marker.
    /// </summary>
    internal static CustodyEvent ReversalRequestRefused(long personId, long itemId, string marker, CustodyReason reason) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ItemText, itemId), CustodyStep.ReversalRequestRefused, reason)
        {
            Reference = marker,
        };

    /// <summary>The refusal of a request that reached more than one marker in one item, by who asked; the item is the domain and the reference names the scope, never a marker.</summary>
    internal static CustodyEvent ReversalRequestRefusedByScope(long personId, int domainId, ReversalScope scope) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.ReversalRequestRefused, CustodyReason.ReversalScope)
        {
            Reference = scope switch
            {
                ReversalScope.Domain => "dominio",
                ReversalScope.ManyItems => "varios-itens",
                ReversalScope.ManyMarkers => "varios-marcadores",
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "The scope of a refusal is the domain, many items or many markers."),
            },
        };

    /// <summary>The event of an authorization, by who authorized; the item is the authorization and the reference the identifier of the request.</summary>
    internal static CustodyEvent ReversalAuthorized(long personId, long authorizationId, long requestId) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ReversalAuthorization, authorizationId), CustodyStep.ReversalAuthorized, CustodyReason.AdministrativeAct)
        {
            Reference = requestId.ToString(CultureInfo.InvariantCulture),
        };

    /// <summary>The refusal of an authorization, by who meant to authorize; the reason is <see cref="CustodyReason.ReversalSelf"/> or <see cref="CustodyReason.ReversalFunction"/>.</summary>
    internal static CustodyEvent ReversalAuthorizationRefused(long personId, long requestId, CustodyReason reason) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ReversalRequest, requestId), CustodyStep.ReversalAuthorizationRefused, reason);

    /// <summary>The decline of a request, by who declined it; the request is never authorized after.</summary>
    internal static CustodyEvent ReversalDeclined(long personId, long requestId) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ReversalRequest, requestId), CustodyStep.ReversalDeclined, CustodyReason.AdministrativeAct);

    /// <summary>The event of a revelation, by who asked; the item is the revelation and the reference the identifier of the authorization it used. Never the identity revealed.</summary>
    internal static CustodyEvent ReversalRevealed(long personId, long revelationId, long authorizationId) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ReversalRevelation, revelationId), CustodyStep.ReversalRevealed, CustodyReason.AdministrativeAct)
        {
            Reference = authorizationId.ToString(CultureInfo.InvariantCulture),
        };

    /// <summary>
    /// The denial of a revelation, by who asked; the item is the authorization, and the reason <see cref="CustodyReason.ReversalExpired"/>, <see cref="CustodyReason.ReversalUsed"/>
    /// or <see cref="CustodyReason.ReversalEmptied"/>.
    /// </summary>
    internal static CustodyEvent ReversalDenied(long personId, long authorizationId, CustodyReason reason) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ReversalAuthorization, authorizationId), CustodyStep.ReversalDenied, reason);

    /// <summary>The event of a batch of keys of a domain wrapped again, by the system; the item is the domain, and the event has no reference.</summary>
    public static CustodyEvent DomainRewrapped(int domainId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.DomainRewrapped, CustodyReason.AdministrativeAct);
    }

    /// <summary>The event of a change of the taxonomy a new version declared, by the system: the item is the domain, and the reference says the change and never the text of the category.</summary>
    /// <param name="domainId">The identifier of the domain.</param>
    /// <param name="change">The kind of the change and the identifier of the category, as the version keeps them.</param>
    internal static CustodyEvent TaxonomyChangeDeclared(int domainId, string change)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.TaxonomyChangeDeclared, CustodyReason.AdministrativeAct) { Reference = change };
    }

    /// <summary>The event of an example found in material that came in, by the system: the item is the domain, and the reference the row that withholds it, never the example nor the item.</summary>
    internal static CustodyEvent ExampleWithheld(int domainId, long withheldId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(withheldId);
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.ExampleWithheld, CustodyReason.AdministrativeAct)
        {
            Reference = string.Create(CultureInfo.InvariantCulture, $"exemplo/{withheldId}"),
        };
    }

    /// <summary>The event of a version that came back into use with its examples looked for in the material, by the system: the item is the domain, and the reference the version and the last item seen.</summary>
    /// <param name="domainId">The identifier of the domain.</param>
    /// <param name="versionId">The row of the version, and never its name.</param>
    /// <param name="lastItem">The last item the domain had when the examples were looked for; zero when it had none.</param>
    internal static CustodyEvent TaxonomyExamplesChecked(int domainId, long versionId, long lastItem)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(versionId);
        ArgumentOutOfRangeException.ThrowIfNegative(lastItem);
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.TaxonomyExamplesChecked, CustodyReason.AdministrativeAct)
        {
            Reference = string.Create(CultureInfo.InvariantCulture, $"versao/{versionId}/item/{lastItem}"),
        };
    }

    /// <summary>The event of a campaign opened by the person; the item is the campaign, and the event says nothing of who is in it.</summary>
    internal static CustodyEvent CampaignOpened(long personId, long campaignId) => AboutCampaign(personId, campaignId, CustodyStep.CampaignOpened);

    /// <summary>The event of the open campaign closed by the person, about the same campaign.</summary>
    internal static CustodyEvent CampaignClosed(long personId, long campaignId) => AboutCampaign(personId, campaignId, CustodyStep.CampaignClosed);

    /// <summary>The event of a divergence opened by the system, in the transaction that writes the second reading; the item is the divergence, and nothing says what differed nor who read.</summary>
    internal static CustodyEvent DivergenceOpened(long divergenceId) =>
        new(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Divergence, divergenceId), CustodyStep.DivergenceOpened, CustodyReason.AdministrativeAct);

    /// <summary>The event of a divergence resolved by the person who arbitrates, about the same divergence; nothing says which reading was chosen.</summary>
    internal static CustodyEvent DivergenceResolved(long personId, long divergenceId) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Divergence, divergenceId), CustodyStep.DivergenceResolved, CustodyReason.AdministrativeAct);

    /// <summary>The event of what was left in the open campaign drawn again by the person, about the same campaign; who received is told by the event of each assignment.</summary>
    internal static CustodyEvent CampaignRedistributed(long personId, long campaignId) => AboutCampaign(personId, campaignId, CustodyStep.CampaignRedistributed);

    /// <summary>The event of the name behind a code of the campaign opened to the person; the reference is the identifier of whom the code is of.</summary>
    internal static CustodyEvent CampaignLabelRead(long personId, long campaignId, long lookedUpId) =>
        AboutCampaign(personId, campaignId, CustodyStep.CampaignLabelRead) with { Reference = PersonReference(lookedUpId) };

    /// <summary>The event of a measurement kept by the person; the item is the measurement and the reference the grant it was made under, and the event says nothing of the numbers.</summary>
    internal static CustodyEvent MeasurementRecorded(long personId, long measurementId, long grantId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(grantId);
        return new CustodyEvent(
            CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Measurement, measurementId), CustodyStep.MeasurementRecorded, CustodyReason.AdministrativeAct)
        {
            Reference = string.Create(CultureInfo.InvariantCulture, $"concessao/{grantId}"),
        };
    }

    /// <summary>The event of an opinion on the set of a campaign kept by the person; the item is the opinion and the reference the grant it was asked under, and the event says neither the answer nor a count.</summary>
    internal static CustodyEvent OpinionIssued(long personId, long opinionId, long grantId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(grantId);
        return new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ReadinessOpinion, opinionId), CustodyStep.OpinionIssued, CustodyReason.AdministrativeAct)
        {
            Reference = string.Create(CultureInfo.InvariantCulture, $"concessao/{grantId}"),
        };
    }

    /// <summary>The event of an attempt to start the language service again, written by the system when it ends: its number and whether the service came back.</summary>
    /// <param name="attempt">The number of the attempt, from one.</param>
    /// <param name="back">Whether the service answered.</param>
    public static CustodyEvent LanguageServiceRestart(int attempt, bool back)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attempt);
        var step = back ? CustodyStep.LanguageServiceRestarted : CustodyStep.LanguageServiceNotRestarted;
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.LanguageService, attempt), step, CustodyReason.AdministrativeAct);
    }

    /// <summary>The event of the shift of the dates drawn for a domain, written by the system in the transaction that keeps it. It says nothing of the shift.</summary>
    /// <param name="domainId">The domain the shift was drawn for.</param>
    public static CustodyEvent DateShiftDrawn(int domainId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(domainId);
        return new CustodyEvent(CustodyAuthor.System, new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.DateShiftDrawn, CustodyReason.AdministrativeAct);
    }

    /// <summary>The event of a request to export asked for by the person; the item is the request.</summary>
    /// <param name="personId">Who asked.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="reference">The campaign, how many items leave and stay out and the digest of the set, as the draft of the request writes them.</param>
    internal static CustodyEvent ExportRequested(long personId, long requestId, string reference) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ExportRequest, requestId), CustodyStep.ExportRequested, CustodyReason.AdministrativeAct) { Reference = reference };

    /// <summary>The event of the decision of the person on a request to export; the item is the request.</summary>
    /// <param name="personId">Who decided.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="approved">Whether it was approved, and not refused.</param>
    /// <param name="reference">What the database says of the decision it kept, which it compares at the commit.</param>
    internal static CustodyEvent ExportDecided(long personId, long requestId, bool approved, string reference) =>
        new(
            CustodyAuthor.Person(personId),
            new CustodyItem(CustodyItemKind.ExportRequest, requestId),
            approved ? CustodyStep.ExportApproved : CustodyStep.ExportRefused,
            CustodyReason.AdministrativeAct)
        {
            Reference = reference,
        };

    /// <summary>The event of the end of a production of an export, by the system; the item is the request.</summary>
    /// <param name="requestId">The request.</param>
    /// <param name="produced">Whether the content is ready, and the production did not stop at a check.</param>
    /// <param name="reference">What the database says of the production it closed, which it compares at the commit.</param>
    internal static CustodyEvent ExportRunEnded(long requestId, bool produced, string reference) =>
        new(CustodyAuthor.System, new CustodyItem(CustodyItemKind.ExportRequest, requestId), produced ? CustodyStep.ExportProduced : CustodyStep.ExportBlocked, CustodyReason.AdministrativeAct)
        {
            Reference = reference,
        };

    /// <summary>The event of the release of a finding by the person who approved the export; the item is the request.</summary>
    /// <param name="personId">Who released it.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="reference">The finding and the reason, which the database compares at the commit.</param>
    internal static CustodyEvent ExportReleased(long personId, long requestId, string reference) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ExportRequest, requestId), CustodyStep.ExportReleased, CustodyReason.AdministrativeAct) { Reference = reference };

    /// <summary>The delivery of an export to who asked for it.</summary>
    /// <param name="personId">Who took it.</param>
    /// <param name="requestId">The request.</param>
    /// <param name="reference">What the database answered of the delivery, which never says who receives it.</param>
    internal static CustodyEvent ExportDelivered(long personId, long requestId, string reference) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.ExportRequest, requestId), CustodyStep.ExportDelivered, CustodyReason.AdministrativeAct) { Reference = reference };

    /// <summary>The writing of an entry of the glossary.</summary>
    /// <param name="personId">Who wrote it.</param>
    /// <param name="entryId">The entry.</param>
    internal static CustodyEvent GlossaryEntryWritten(long personId, long entryId) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.GlossaryEntry, entryId), CustodyStep.GlossaryEntryWritten, CustodyReason.AdministrativeAct);

    /// <summary>The raising of a doubt about a term.</summary>
    /// <param name="personId">Who raised it.</param>
    /// <param name="doubtId">The doubt.</param>
    internal static CustodyEvent GlossaryDoubtRaised(long personId, long doubtId) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.GlossaryDoubt, doubtId), CustodyStep.GlossaryDoubtRaised, CustodyReason.AdministrativeAct);

    /// <summary>The making of a decision of criterion.</summary>
    /// <param name="personId">Who decided.</param>
    /// <param name="decisionId">The decision.</param>
    internal static CustodyEvent CriterionDecided(long personId, long decisionId) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.CriterionDecision, decisionId), CustodyStep.CriterionDecided, CustodyReason.AdministrativeAct);

    /// <summary>The event of a break of the chain recorded as tampering.</summary>
    /// <param name="personId">Who recorded it.</param>
    /// <param name="document">The document that concluded it, by its protocol.</param>
    internal static CustodyEvent TamperingRecorded(long personId, string document) =>
        WithReference(new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.CustodyChain, 0), CustodyStep.TamperingRecorded, CustodyReason.AdministrativeAct), document);

    /// <summary>The event of the decision that a domain exports again after the tampering recorded.</summary>
    /// <param name="personId">Who decided.</param>
    /// <param name="domainId">The domain.</param>
    /// <param name="document">The document of the decision, by its protocol.</param>
    internal static CustodyEvent TamperingDecided(long personId, int domainId, string document) =>
        WithReference(new CustodyEvent(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Domain, domainId), CustodyStep.TamperingDecided, CustodyReason.AdministrativeAct), document);

    private static CustodyEvent AboutCampaign(long personId, long campaignId, CustodyStep step) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Campaign, campaignId), step, CustodyReason.AdministrativeAct);

    private static CustodyEvent AboutReport(long personId, long reportId, long itemId, CustodyStep step) =>
        new(CustodyAuthor.Person(personId), new CustodyItem(CustodyItemKind.Report, reportId), step, CustodyReason.AdministrativeAct)
        {
            Reference = string.Create(CultureInfo.InvariantCulture, $"item/{itemId}"),
        };

    private static string PersonReference(long personId) => string.Create(CultureInfo.InvariantCulture, $"pessoa/{personId}");

    /// <summary>A segment of a template as the chain keeps it: a key by its name alone, without braces, constraint nor default.</summary>
    private static string KeyName(string segment) => segment.StartsWith('{') ? segment.Trim('{', '}', '*').Split(':', '=', '?')[0] : segment;
}
