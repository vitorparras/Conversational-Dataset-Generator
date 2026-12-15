using Core.Tests.Architecture.CodeRules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// A mechanism of suggestion reads no annotation: a suggestion learned from the labels of the same item would show one person what another decided, and the labels would no longer
/// be independent. Its sources name no type of the annotation, nothing of the persistence, and no statement over the table of the annotations.
/// </summary>
internal static class SuggestionMechanismRules
{
    private const string AnnotationPrefix = "Annotation";
    private const string Persistence = "Persistence";

    /// <summary>The sources of the mechanisms of suggestion.</summary>
    public static IReadOnlyList<SourceFile> MechanismFiles() =>
        [.. Directory.EnumerateFiles(Path.Combine(SourceTree.CoreRoot, "src", "Core.Annotation", "Suggesting"), "*.cs").Order(StringComparer.Ordinal).Select(SourceFile.Read)];

    /// <summary>Every name of the annotation or of the persistence, and every literal that names the annotation, in the files given.</summary>
    public static IEnumerable<Violation> Check(IEnumerable<SourceFile> files) =>
        files.SelectMany(file => Names(file).Concat(Literals(file))).OrderBy(violation => violation.File, StringComparer.Ordinal).ThenBy(violation => violation.Line);

    private static IEnumerable<Violation> Names(SourceFile file) =>
        file.Root.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Where(name => ReadsAnnotations(name.Identifier.ValueText))
            .Select(name => new Violation(file.Path, SourceFile.LineOf(name), $"{name.Identifier.ValueText}: a mechanism of suggestion reads no annotation"));

    private static IEnumerable<Violation> Literals(SourceFile file) =>
        file.Root.DescendantNodes()
            .Where(node => TextOf(node).Contains("annotation", StringComparison.OrdinalIgnoreCase))
            .Select(node => new Violation(file.Path, SourceFile.LineOf(node), "a statement over the annotations: a mechanism of suggestion reads no annotation"));

    /// <summary>The text of a literal, or of a piece of an interpolated one; empty for any other node.</summary>
    private static string TextOf(SyntaxNode node) => node switch
    {
        LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,
        InterpolatedStringTextSyntax text => text.TextToken.ValueText,
        _ => string.Empty,
    };

    /// <summary>A type of the annotation, as AnnotationLabel or Annotations, or the persistence; the namespace of the module, Annotation alone, is neither.</summary>
    private static bool ReadsAnnotations(string name) =>
        (name.StartsWith(AnnotationPrefix, StringComparison.Ordinal) && name.Length > AnnotationPrefix.Length) || string.Equals(name, Persistence, StringComparison.Ordinal);
}
