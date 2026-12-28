namespace Core.Persistence.Content.Exporting;

/// <summary>What a production of an export was made by.</summary>
/// <param name="Core">The version of the program.</param>
/// <param name="Sanitization">The version of the sanitization in use, as its digest.</param>
public sealed record ExportRunVersions(string Core, string Sanitization);
