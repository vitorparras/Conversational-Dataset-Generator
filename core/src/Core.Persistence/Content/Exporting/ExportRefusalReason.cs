namespace Core.Persistence.Content.Exporting;

/// <summary>Why who decides refused a request to export; a list that is closed, since no text is taken.</summary>
public enum ExportRefusalReason
{
    /// <summary>The set is not the one that should leave.</summary>
    WrongSet,

    /// <summary>Who receives it or the contract is wrong.</summary>
    WrongRecipient,

    /// <summary>The condition of use is wrong.</summary>
    WrongCondition,

    /// <summary>Another reason, which is not said.</summary>
    Other,
}
