namespace Core.Persistence.Content.Exporting;

/// <summary>What became of the closing of a production of an export.</summary>
public enum ExportRunOutcome
{
    /// <summary>It closed with its content ready, with its event.</summary>
    Ready,

    /// <summary>It closed at the check that stopped it, with its event.</summary>
    Blocked,

    /// <summary>The domain holds no such production still open, and nothing was written.</summary>
    NotOpen,

    /// <summary>The chain did not take the event, and the production is still open.</summary>
    NotRecorded,
}
