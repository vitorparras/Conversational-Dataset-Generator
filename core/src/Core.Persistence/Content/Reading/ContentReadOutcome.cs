namespace Core.Persistence.Content.Reading;

/// <summary>How a reading of protected content ended; the text exists only when it was read.</summary>
public enum ContentReadOutcome
{
    /// <summary>The event of the reading is in the chain and the content was opened.</summary>
    Read,

    /// <summary>The domain holds no such item, or the domain declared is not its own; nothing was read, and nothing is recorded.</summary>
    NotFound,

    /// <summary>The item exists and the column holds nothing, because the stage that makes it has not run or the text is legitimately empty; nothing was read.</summary>
    Empty,

    /// <summary>The chain did not accept the event of the reading, so the content was not opened.</summary>
    NotRecorded,

    /// <summary>The item was emptied, and what it held is gone for good; nothing was read, and nothing is recorded, because there was nothing to read.</summary>
    Emptied,

    /// <summary>The envelope, or the key of its row, is sealed under a label the installation did not load; nothing was read and nothing is recorded, and the label is named.</summary>
    LabelMissing,

    /// <summary>The loss of the key this content is sealed under was declared; nothing was read and nothing is recorded, and the scope of the loss is named.</summary>
    KeyLossDeclared,

    /// <summary>The item is not cleared for the version of the sanitizer it holds, so its text is withheld; nothing was read, and nothing is recorded.</summary>
    Withheld,

    /// <summary>The person who reads holds no grant valid in the domain; nothing was read, and nothing is recorded.</summary>
    WithoutGrant,

    /// <summary>The page that asked saw fewer readings than the chain holds, so the opening was sent again; nothing was read, and nothing is recorded.</summary>
    Repeated,
}
