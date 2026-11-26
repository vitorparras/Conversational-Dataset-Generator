using System.Collections.Frozen;

namespace Core.Platform.Logging;

/// <summary>The fields whose text a log line may carry: each names something that quotes nothing from the material. Any other text is erased, classified or not.</summary>
internal static class LogFields
{
    private static readonly FrozenSet<string> Declared = new[]
    {
        "Address", "Check", "Commit", "ContractVersion", "CoreVersion", "Current", "Detail", "Failure", "FailureType", "File",
        "Installation", "ItemId", "Kind", "LanguageServiceVersion", "LastRecoveryTest", "ModelVersion", "Network", "Reason",
        "Reference", "Registered", "Role", "SchemaVersion", "Sequences", "SqlState", "Step", "Table", "Where", "WorkingTree",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the value of the field may be written as it is: a value that cannot hold text, or the text of a declared field.</summary>
    public static bool Shows(string key, object? value) => HoldsNoText(value) || Declared.Contains(key);

    private static bool HoldsNoText(object? value) =>
        value is null or Enum or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
            or Guid or DateTime or DateTimeOffset or TimeSpan;
}
