using System.Collections.Frozen;

namespace Core.Platform.Logging;

/// <summary>The fields whose text a log line may carry: each names something that quotes nothing from the material. Any other text is erased, classified or not.</summary>
internal static class LogFields
{
    /// <summary>The types of a value that cannot hold text: numbers, truth values, identifiers, instants and durations.</summary>
    private static readonly FrozenSet<Type> HoldsNoText = new[]
    {
        typeof(bool), typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong),
        typeof(float), typeof(double), typeof(decimal), typeof(Guid), typeof(DateTime), typeof(DateTimeOffset), typeof(TimeSpan),
    }.ToFrozenSet();

    /// <summary>Whether the value of the field may be written as it is: a value that cannot hold text, or the text of a declared field.</summary>
    internal static bool Shows(string key, object? value) => value is null or Enum || HoldsNoText.Contains(value.GetType()) || Declared(key);

    /// <summary>Whether the key names a declared field, in any case.</summary>
    private static bool Declared(string key)
    {
        // Built on each call, never held in a static: the mutation test server keeps a static from one mutant to the next.
        ReadOnlySpan<string> declared =
        [
            "Address", "Check", "Commit", "ContractVersion", "CoreVersion", "Current", "Detail", "Failure", "FailureType", "File",
            "Installation", "ItemId", "Kind", "LanguageServiceVersion", "LastRecoveryTest", "ModelVersion", "Network", "Reason",
            "Reference", "Registered", "Role", "SchemaVersion", "Sequences", "SqlState", "Step", "Table", "Where", "WorkingTree",
        ];
        return declared.Contains(key, StringComparer.OrdinalIgnoreCase);
    }
}
