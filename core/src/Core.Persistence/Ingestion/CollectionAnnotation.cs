namespace Core.Persistence.Ingestion;

/// <summary>How far the annotation of an item of the stock is. It tells whether two readings differ, never what each one says nor whose it is; the states of the divergence are of the last campaign of the item, and never of one that lost its text.</summary>
public enum CollectionAnnotation
{
    /// <summary>Nobody annotated the item.</summary>
    None,

    /// <summary>Somebody annotated it, and another it is assigned to has not yet.</summary>
    Waiting,

    /// <summary>Everybody it is assigned to annotated it.</summary>
    Closed,

    /// <summary>Two readings of it differ and nobody arbitrated yet.</summary>
    InDivergence,

    /// <summary>Two readings of it differed and the arbitration chose one.</summary>
    Resolved,

    /// <summary>The arbitration found it undecidable, or nobody who read it could decide.</summary>
    Undecidable,
}
