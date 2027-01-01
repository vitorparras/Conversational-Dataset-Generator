namespace Core.Persistence.Custody;

/// <summary>The kinds of item a custody event may be about; the list lives here only, so that no free text reaches the chain.</summary>
public enum CustodyItemKind
{
    /// <summary>A person of the registry.</summary>
    Person,

    /// <summary>An item of the content, which holds the raw and the sanitized text.</summary>
    ItemText,

    /// <summary>The map that reverses the pseudonyms of an item.</summary>
    ReversalMap,

    /// <summary>The chain itself: what a verification of the chain is about.</summary>
    CustodyChain,

    /// <summary>An epoch of the content keys, by its number: what a rotation of the epoch is about.</summary>
    ContentEpoch,

    /// <summary>A domain of the installation, by its identifier: what the creation of a domain is about.</summary>
    Domain,

    /// <summary>An attempt to sign in, by the number of its row: what the entry steps are about.</summary>
    SignInAttempt,

    /// <summary>The master key of the installation: what the declaration of its loss is about; the id is the set of what was tried to recover it.</summary>
    MasterKey,

    /// <summary>A batch of ingestion, by its identifier: what the opening and the closing of a batch are about.</summary>
    IngestionBatch,

    /// <summary>A change of configuration submitted on the screen, by its identifier: what its submission is about.</summary>
    ConfigurationChange,

    /// <summary>A request of the rerun of the sanitization, by its identifier.</summary>
    SanitizationRerun,

    /// <summary>A request to reverse a marker, by its identifier.</summary>
    ReversalRequest,

    /// <summary>An authorization of a request to reverse a marker, by its identifier.</summary>
    ReversalAuthorization,

    /// <summary>A revelation of a marker, the single use of an authorization, by its identifier.</summary>
    ReversalRevelation,

    /// <summary>A grant of a domain to a person, by its identifier: what the grant and its revocation are about.</summary>
    DomainGrant,

    /// <summary>A declaration of who answers for one of the keeps of the custody, by its identifier.</summary>
    Custodian,

    /// <summary>An annotation, by its identifier: what its recording is about.</summary>
    Annotation,

    /// <summary>A report of personal data, by its identifier: what its recording and its decision are about.</summary>
    Report,

    /// <summary>A campaign, by its identifier: what its opening and its closing are about.</summary>
    Campaign,

    /// <summary>A divergence between the two readings of an item, by its identifier: what its opening and its resolution are about.</summary>
    Divergence,

    /// <summary>A measurement of a campaign, by its identifier: what its keeping is about.</summary>
    Measurement,

    /// <summary>An opinion on the set of a campaign, by its identifier: what its giving is about.</summary>
    ReadinessOpinion,

    /// <summary>The language service, by the number of the attempt to start it again.</summary>
    LanguageService,

    /// <summary>A request to export the set of a campaign, by its identifier: what its asking is about.</summary>
    ExportRequest,

    /// <summary>An entry of the glossary, by its identifier: what its writing is about.</summary>
    GlossaryEntry,

    /// <summary>A doubt about a term, by its identifier: what its raising is about.</summary>
    GlossaryDoubt,

    /// <summary>A decision of criterion, by its identifier: what its making is about.</summary>
    CriterionDecision,

    /// <summary>A reading of an item by its spans, by its identifier: what its recording is about.</summary>
    SpanReading,
}
