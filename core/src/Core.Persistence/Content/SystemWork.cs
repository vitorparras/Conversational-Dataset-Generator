namespace Core.Persistence.Content;

/// <summary>The works of the system that open content with no person behind them; the database knows each by its name and by no other.</summary>
public enum SystemWork
{
    /// <summary>The rerun of the sanitization, which reads and writes the items of a batch.</summary>
    SanitizationRerun = 1,

    /// <summary>The rotation of the epoch, which wraps the keys again.</summary>
    Rotation,

    /// <summary>The rewrap of the keys of one domain.</summary>
    Rewrap,

    /// <summary>The copy of the data.</summary>
    Copy,

    /// <summary>The rehearsal of the recovery, which opens a sample of the copy.</summary>
    RecoveryRehearsal,

    /// <summary>The verification of the guarantees of the server, which opens a sample of the content and looks at the epochs in use.</summary>
    GuaranteeCheck,

    /// <summary>The clean-up of a submission whose writing failed, which rejects its batch even when the grant of who submitted was revoked meanwhile.</summary>
    SubmissionCleanUp,

    /// <summary>The load of the taxonomies at the start, which writes the version of each domain it has not seen, and the draw of the shift of the dates of a domain that holds none.</summary>
    Taxonomy,

    /// <summary>The assignment by the rule of the domain, when a batch is accepted or a grant is written, and the counting of how far an item is.</summary>
    Assignment,

    /// <summary>The discard of the drafts of the annotation past their term, the one work that reaches a draft, which it only removes.</summary>
    DraftDiscard,

    /// <summary>The check that looks for the example of an entry of the glossary in the material of the domain, before the entry is written.</summary>
    GlossaryCheck,
}
