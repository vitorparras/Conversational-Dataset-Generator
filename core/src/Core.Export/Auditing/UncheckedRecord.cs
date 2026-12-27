namespace Core.Export.Auditing;

/// <summary>A record whose code no names came for, so that the names of its own conversation were not looked for.</summary>
/// <param name="File">The name of the file.</param>
/// <param name="Record">The record of the file.</param>
public sealed record UncheckedRecord(string File, int Record);
