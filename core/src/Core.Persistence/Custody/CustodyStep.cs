namespace Core.Persistence.Custody;

/// <summary>The steps a custody event may record; the list lives here only, so that no free text reaches the chain.</summary>
public enum CustodyStep
{
    /// <summary>A person was added.</summary>
    PersonCreated,

    /// <summary>A person was deactivated.</summary>
    PersonDeactivated,

    /// <summary>A person was given another function.</summary>
    PersonFunctionChanged,

    /// <summary>The password of a person was set.</summary>
    PersonPasswordSet,

    /// <summary>An earlier event was corrected; the correction is an event of its own.</summary>
    Correction,

    /// <summary>The raw text of an item was read.</summary>
    RawTextRead,

    /// <summary>The sanitized text of an item was read.</summary>
    SanitizedTextRead,

    /// <summary>The map that reverses the pseudonyms of an item was read.</summary>
    ReversalEntriesRead,

    /// <summary>The chain was verified end to end; the reason says whether it held.</summary>
    VerifyChain,

    /// <summary>An item of the content was emptied, with the map that reverses its pseudonyms; the reason says why it was asked for.</summary>
    ItemEmptied,

    /// <summary>The emptying of an item was refused; the reason says why, and the item stays as it was.</summary>
    ItemEmptyingRefused,

    /// <summary>The keys of the content were wrapped again under a newer epoch; the item is that epoch.</summary>
    EpochRotated,

    /// <summary>A domain was created, with the keys of its purposes named in the custody; the item is the domain.</summary>
    DomainCreated,

    /// <summary>The seal of the chain was recorded: the item is the chain, its id is the sequence of the event sealed, which is also the number of events the seal counts.</summary>
    SealRecorded,

    /// <summary>A domain passed to write under the next generation of its labels; the item is the domain and the reference is the generation.</summary>
    DomainLabelRotated,

    /// <summary>An attempt to sign in was accepted: the item is the attempt, the author is the person who signed in.</summary>
    SignInAccepted,

    /// <summary>An attempt to sign in was refused: the item is the attempt, and the reason says why, with the person as the author only when the password was wrong.</summary>
    SignInRefused,

    /// <summary>The credential of a person was derived again at sign-in, under the current work factor: the item and the author are that person.</summary>
    CredentialRecomputed,

    /// <summary>
    /// The loss of the master key, or of one label, was declared by whoever operates: the item is the key, its id is what was tried, and the reference is the scope.
    /// There is no way back.
    /// </summary>
    KeyLossDeclared,

    /// <summary>
    /// The recovery was rehearsed in a clean environment and its receipt was checked against the chain and the key of the production;
    /// the item is the key and its id the top of the copy.
    /// </summary>
    RecoveryTested,

    /// <summary>The guarantees of the server were conferred; the reason says whether every one held, and the item says which did not.</summary>
    VerifyGuarantees,

    /// <summary>A migration began with the credential that owns the tables; the reference says what for and the tip of the chain it found.</summary>
    OwnerWindowOpened,

    /// <summary>The window of the owner credential was closed by the application at its start; the reason says whether the chain and the guarantees held.</summary>
    OwnerWindowClosed,

    /// <summary>A copy of the data was put back in a new database; the reason says whether the chain and the guarantees held, and the reference says which copy and the tip before and after.</summary>
    Restored,

    /// <summary>The result of the rehearsal of a restore: the item is the chain, its id is the mask of what did not hold (zero when everything held) and the reference names it.</summary>
    RestoreRehearsed,

    /// <summary>A label of a domain was revoked, so that it encrypts nothing new and still decrypts; the item is the domain and the reference is the label.</summary>
    DomainLabelRevoked,

    /// <summary>A batch of the keys of a domain was wrapped again under the newest generation of its labels not revoked; the item is the domain.</summary>
    DomainRewrapped,

    /// <summary>A batch of ingestion was opened, with no content, by a person; the item is the batch.</summary>
    BatchOpened,

    /// <summary>A batch of ingestion was closed, accepted or rejected; the item is the batch, the reason says which, and a rejection carries its motive as the reference.</summary>
    BatchClosed,

    /// <summary>A person changed their own password: the item and the author are that person and the reference is how many of their other sessions it ended, never a value of a password.</summary>
    PasswordChanged,

    /// <summary>A person submitted a change of configuration on the screen; the item is the submission, which holds the key, the value and the motive, and the event has no reference.</summary>
    ConfigurationSubmitted,

    /// <summary>The origin that a submission declared for its batch was read; the item is the batch.</summary>
    OriginRead,

    /// <summary>The occurrences found in an item, with the destination of each, were read; the item is the one read from.</summary>
    OccurrencesRead,

    /// <summary>The sample of a batch was drawn by the system, once, at the request of the person who reviews it; the item is the batch.</summary>
    BatchSampled,

    /// <summary>The sample of a batch was reviewed, by a person: the item is the batch, and the reason says whether the review found personal data not treated.</summary>
    BatchReviewed,

    /// <summary>The items of a batch were sanitized by the submission: the item is the batch and the reference is the version of the list of steps, never a word of the content.</summary>
    BatchSanitized,

    /// <summary>Another person approved a change of configuration submitted; the item is the submission and the reference is the sequence of the event of the submission.</summary>
    ConfigurationApproved,

    /// <summary>Another person refused a change of configuration submitted; the item is the submission and the reference is the sequence of the event of the submission.</summary>
    ConfigurationRefused,

    /// <summary>The core started with the value an approved change asked for; the item is the submission, the author the system and the reference the sequence of the approval.</summary>
    ConfigurationInForce,

    /// <summary>The core judged that an approved change of configuration will never be applied; the author is the system and the reference the reason code and the approval sequence.</summary>
    ConfigurationNotApplied,

    /// <summary>The technical administration corrected the e-mail address of a person; the item is that person, the author the one who corrected, and the event holds no address.</summary>
    PersonEmailCorrected,

    /// <summary>A person of the curation asked the rerun of the sanitization to a version of the steps; the item is the request and the reference the version.</summary>
    SanitizationRerun,

    /// <summary>The system concluded the rerun of one item; the item is the item, the reason the result and the reference the version the request reruns to.</summary>
    ItemResanitized,

    /// <summary>The items of a batch were pseudonymized, each with its map; written in the transaction that accepts the batch, by who accepts it. The item is the batch, with no reference.</summary>
    BatchPseudonymized,

    /// <summary>A person asked to reverse one marker in one item; the item is the request and the reference the marker. Why and for what go sealed in the request, never here.</summary>
    ReversalRequested,

    /// <summary>A request to reverse was refused: by the function, about the item with the marker as the reference, or by the scope, about the domain with the scope as the reference.</summary>
    ReversalRequestRefused,

    /// <summary>A person read the sealed text of a request to reverse; the item is the request, with no reference.</summary>
    ReversalRequestRead,

    /// <summary>Another person of the curation authorized a request to reverse until a moment; the item is the authorization and the reference the identifier of the request.</summary>
    ReversalAuthorized,

    /// <summary>The authorization of a request to reverse was refused, to who asked or to who holds no function of the curation; the item is the request, with no reference.</summary>
    ReversalAuthorizationRefused,

    /// <summary>A person of the curation declined a request to reverse, which is never authorized after; the item is the request, with no reference.</summary>
    ReversalDeclined,

    /// <summary>
    /// Who asked revealed the marker, recorded and committed before the map is opened; the item is the revelation and the reference the identifier of the authorization. The identity
    /// revealed never goes in the event.
    /// </summary>
    ReversalRevealed,

    /// <summary>The revelation was denied to who asked: the authorization expired, was used, or the item was emptied; the item is the authorization, with no reference.</summary>
    ReversalDenied,

    /// <summary>The pseudonymized text of an item was read, recorded before the text is opened.</summary>
    PseudonymizedTextRead,

    /// <summary>
    /// The clearance of an item read it, by the system, in the transaction that wrote the item and cleared it: the item is the one cleared, the reason is the reading, and there is no
    /// reference.
    /// </summary>
    ItemCleared,

    /// <summary>A domain was granted to a person, by the system with the owner credential: the item is the grant and the reference the term the person took. Never the purpose.</summary>
    DomainGranted,

    /// <summary>A grant of a domain was revoked, by the system with the owner credential: the item is the grant, with no reference.</summary>
    DomainGrantRevoked,

    /// <summary>
    /// The administration reset the password of a person with a link of one use: the password in force stopped and the sessions ended. The item is the person and the reference how many
    /// sessions ended and the way the link goes; never the secret nor the address.
    /// </summary>
    PasswordResetIssued,

    /// <summary>A route that exists was refused to the person of the session; the item is that person, the reason why and the reference the template of the route, never the path asked.</summary>
    AccessRefused,
    /// <summary>A person was declared to answer for the key of the reversal or for the owner credential, by the system with the owner credential: the item is the declaration and the reference the role, never a name.</summary>
    CustodianDeclared,

    /// <summary>A person read the counts of a domain or the measurements of a campaign, never a text: the item is the domain, the reference the grant and the slice, never a number read.</summary>
    MetricsRead,

    /// <summary>A person recorded an annotation: the item is the annotation, never a category nor a word of the material.</summary>
    AnnotationRecorded,

    /// <summary>Items were assigned to a person: the item is the one assigned, the batch accepted or the grant written, and the reference the person, never a name.</summary>
    AssignmentMade,

    /// <summary>The assignments of a person were removed: the item is the one unassigned or the grant that ended, and the reference the person.</summary>
    AssignmentRemoved,

    /// <summary>An assignment to a person who does not annotate in the domain was refused: the item is the one asked for and the reference the person.</summary>
    AssignmentRefused,

    /// <summary>An entry of the glossary was refused because its example occurs in the material: the item is the domain, the author who asked, and nothing says which example nor where.</summary>
    GlossaryExampleRefused,

    /// <summary>A person who annotates reported personal data in a span of an item: the item of the event is the report and the reference the item of the text, never the span.</summary>
    ReportRecorded,

    /// <summary>A report of personal data was found to be one, by who curates the domain, with the same reference.</summary>
    ReportConfirmed,

    /// <summary>A report of personal data was found not to be one, by who curates the domain, with the same reference; the text stays as it was.</summary>
    ReportRejected,

    /// <summary>A new version of the taxonomy declared what became of a category: by the system, about the domain, with the kind of the change and the category as the reference.</summary>
    TaxonomyChangeDeclared,

    /// <summary>A campaign was declared and opened by who curates the domain; the item is the campaign.</summary>
    CampaignOpened,

    /// <summary>The open campaign was closed by who curates the domain; the item is the campaign.</summary>
    CampaignClosed,

    /// <summary>Who curates confirmed that what looked like personal data in the text of an entry of the glossary or of a criterion is not: the item is the domain, and nothing says which text.</summary>
    FreeTextConfirmed,

    /// <summary>The second independent reading of an item did not agree with the first: by the system, in the transaction that writes the reading, about the divergence; nothing says what differed.</summary>
    DivergenceOpened,

    /// <summary>A divergence was resolved by who arbitrates and wrote neither reading; the item is the divergence, and nothing says which reading was chosen.</summary>
    DivergenceResolved,

    /// <summary>What the people who left an open campaign had not annotated was drawn again among the others, by who curates the domain; the item is the campaign.</summary>
    CampaignRedistributed,

    /// <summary>Who curates the domain opened the name behind one code of a campaign: the item is the campaign, and the reference is the person, never the code nor the name.</summary>
    CampaignLabelRead,

    /// <summary>A campaign was measured and the measurement kept, under the grant the reference names; the item is the measurement, and nothing says what it gave.</summary>
    MeasurementRecorded,

    /// <summary>The example of an entry of the glossary or of a category was found in material that came in: by the system, about the domain, with the row that withholds it as the reference.</summary>
    ExampleWithheld,

    /// <summary>A version of the taxonomy recorded before came back into use with no example in the material: by the system, about the domain, with the version and the last item seen as the reference.</summary>
    TaxonomyExamplesChecked,

    /// <summary>An opinion on the set of a campaign was given and kept, under the grant the reference names; the item is the opinion, and nothing says which it was.</summary>
    OpinionIssued,

    /// <summary>The language service, whose process had ended, answered again after the attempt whose number the item is.</summary>
    LanguageServiceRestarted,

    /// <summary>The language service did not answer after the attempt whose number the item is.</summary>
    LanguageServiceNotRestarted,

    /// <summary>The shift of the dates of a domain was drawn and kept: by the system, about the domain, with nothing of the shift.</summary>
    DateShiftDrawn,

    /// <summary>An export was asked for; the item is the request, and the reference the campaign, how many items leave and stay out and the digest of the set, never who receives it nor the contract.</summary>
    ExportRequested,

    /// <summary>An export asked for by another person was approved; the item is the request, and the reference repeats what the event of the request said, with who asked and until when it holds.</summary>
    ExportApproved,

    /// <summary>An export asked for by another person was refused; the item is the request, and the reference repeats what the event of the request said, with who asked and the reason.</summary>
    ExportRefused,

    /// <summary>Who receives an export and its contract were opened; the item is the request, and nothing says what they are.</summary>
    ExportRequestRead,

    /// <summary>A production of an export ended with its content ready; the item is the request, and the reference the production, the digest of the content, the seal accepted and the versions.</summary>
    ExportProduced,

    /// <summary>A production of an export stopped at one of the checks; the item is the request, and the reference the production, the check, the seal accepted, when one was, and the versions.</summary>
    ExportBlocked,

    /// <summary>What the audit found at one place of the files of an export was released by who approved it; the item is the request, and the reference the finding and the reason.</summary>
    ExportReleased,

    /// <summary>A break of the chain was recorded as tampering; the item is the chain, with no number, and the reference the document that concluded it.</summary>
    TamperingRecorded,

    /// <summary>Who curates the domain decided that it exports again after the tampering recorded; the item is the domain, and the reference the document of the decision.</summary>
    TamperingDecided,

    /// <summary>An export was delivered to who asked for it; the item is the request, and the reference the delivery, the production, the mark, the digests and the condition, never who receives it.</summary>
    ExportDelivered,

    /// <summary>An entry of the glossary was written; the item is the entry, by its number, and nothing of its text.</summary>
    GlossaryEntryWritten,

    /// <summary>A doubt about a term was raised; the item is the doubt, by its number, and nothing of its text.</summary>
    GlossaryDoubtRaised,

    /// <summary>A question of criterion was decided; the item is the decision, by its number, and nothing of its text.</summary>
    CriterionDecided,

    /// <summary>The entries a domain had before each one had its event were counted; the item is the domain, and the reference how many and up to which number.</summary>
    GlossaryEntryCounted,

    /// <summary>The doubts a domain had before each one had its event were counted; the item is the domain, and the reference how many and up to which number.</summary>
    GlossaryDoubtCounted,

    /// <summary>The decisions of criterion a domain had before each one had its event were counted; the item is the domain, and the reference how many and up to which number.</summary>
    CriterionDecisionCounted,

    /// <summary>A person finished reading an item by its spans; the item is the reading, by its number, and nothing of what it says.</summary>
    ReadingRecorded,
}
