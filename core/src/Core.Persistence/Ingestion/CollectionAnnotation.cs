namespace Core.Persistence.Ingestion;

/// <summary>How far the annotation of an item of the stock is. It never tells whether the decisions of two people differ.</summary>
public enum CollectionAnnotation
{
    /// <summary>Nobody annotated the item.</summary>
    None,

    /// <summary>Somebody annotated it, and another it is assigned to has not yet.</summary>
    Waiting,

    /// <summary>Everybody it is assigned to annotated it.</summary>
    Closed,
}
