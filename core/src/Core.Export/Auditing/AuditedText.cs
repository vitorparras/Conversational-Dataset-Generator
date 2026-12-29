namespace Core.Export.Auditing;

/// <summary>A text of a file, decoded: a whole file, or a string, an integer or the name of a property of a JSON record.</summary>
/// <param name="File">The name of the file.</param>
/// <param name="Record">The record of the file, from one; a file that is not of lines has one.</param>
/// <param name="Part">Which text of the record it is, from zero, in the order they are written.</param>
/// <param name="Code">The code at the root of the record, of an item or a conversation; null when it has none, and empty when it is no text.</param>
/// <param name="Text">The text.</param>
public sealed record AuditedText(string File, int Record, int Part, string? Code, string Text)
{
    /// <summary>Whether it is a model the manifest declares, in the field of the models and in no other.</summary>
    public bool IsModel { get; init; }

    /// <summary>The place only: the text may hold what should not leave.</summary>
    public override string ToString() => $"AuditedText {{ File = {File}, Record = {Record}, Part = {Part} }}";
}
