namespace Core.Export;

/// <summary>What stops an export.</summary>
public enum ExportRefusalKind
{
    /// <summary>The campaign has no opinion.</summary>
    WithoutOpinion,

    /// <summary>The set changed after the opinion, and another one is needed.</summary>
    OutdatedOpinion,

    /// <summary>The opinion says the set is not ready; the details are the items still waiting.</summary>
    NotReady,

    /// <summary>There are reports of personal data still open.</summary>
    OpenReport,

    /// <summary>There are texts held until they are sanitized again.</summary>
    HeldText,

    /// <summary>A label is not one of the version of the campaign; the details are the items that carry it.</summary>
    ForeignLabel,

    /// <summary>The readings were made under more than one version; the names are the versions, and the details the categories that keep them from being put together.</summary>
    MixedVersions,

    /// <summary>The version of the campaign, which the name is, is kept without its text, and the file carries it.</summary>
    VersionWithoutText,

    /// <summary>There is material stricter than what the contract covers; the names are its conditions.</summary>
    ConditionNotCovered,

    /// <summary>The domain does not declare a limit of sufficiency; the names are the ones missing.</summary>
    FloorNotDeclared,

    /// <summary>Fewer items would leave than the domain accepts.</summary>
    TooFewItems,

    /// <summary>A category has fewer items than the domain accepts.</summary>
    TooFewInCategory,

    /// <summary>The largest category is more times the smallest than the domain accepts.</summary>
    TooUneven,

    /// <summary>The domain holds no shift of the dates yet: the start of the server draws it, never the export.</summary>
    ShiftNotDrawn,

    /// <summary>The domain holds a shift of the dates that does not open, and no other takes its place.</summary>
    ShiftLost,

    /// <summary>The master key was not read, so the shift of the dates could not be opened now.</summary>
    ShiftUnread,

    /// <summary>The synthetic set shows nothing of a step of the sanitization; the names are the steps, and only a change of the program mends it.</summary>
    StepWithoutACase,
}
