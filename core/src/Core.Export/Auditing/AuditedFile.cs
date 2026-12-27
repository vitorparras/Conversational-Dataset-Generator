namespace Core.Export.Auditing;

/// <summary>A file as it would leave.</summary>
/// <param name="Name">The name of the file in the dataset.</param>
/// <param name="Content">Its bytes.</param>
public sealed record AuditedFile(string Name, ReadOnlyMemory<byte> Content);
