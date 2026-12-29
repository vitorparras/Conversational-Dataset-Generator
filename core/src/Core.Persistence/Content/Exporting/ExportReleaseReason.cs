namespace Core.Persistence.Content.Exporting;

/// <summary>Why who approved an export released what the audit found; a list that is closed, since no text is taken.</summary>
public enum ExportReleaseReason
{
    /// <summary>The number of an order or of a protocol.</summary>
    ProtocolNumber,

    /// <summary>An amount or a quantity.</summary>
    Amount,

    /// <summary>An example that was made up.</summary>
    InventedExample,

    /// <summary>Another stretch, which is of nobody.</summary>
    Other,
}
