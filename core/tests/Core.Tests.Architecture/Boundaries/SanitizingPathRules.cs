using Core.Tests.Architecture.CodeRules;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// A text is sanitized on one path (contracts of phase 004): only the sanitizer asks a step for its edits, since it is the one that widens a removal over the occurrences it touches
/// and carries every occurrence through what the step wrote, and only the composition root builds the sanitizer, with the steps in force.
/// </summary>
internal static class SanitizingPathRules
{
    private const string SanitizerFile = "Sanitizer.cs";
    private const string RootFile = "CompositionRoot.cs";

    /// <summary>Every call for the edits of a step outside the sanitizer, and every sanitizer built outside the composition root.</summary>
    public static IEnumerable<Violation> Check(IEnumerable<SourceFile> files) =>
        files.SelectMany(file => AskingForEdits(file).Concat(BuildingTheSanitizer(file)))
            .OrderBy(violation => violation.File, StringComparer.Ordinal)
            .ThenBy(violation => violation.Line);

    private static IEnumerable<Violation> AskingForEdits(SourceFile file) =>
        string.Equals(file.FileName, SanitizerFile, StringComparison.Ordinal)
            ? []
            : file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Where(call => call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Edits" } && call.ArgumentList.Arguments.Count == 1)
                .Select(call => new Violation(file.Path, SourceFile.LineOf(call), $"the edits of a step are asked for outside the sanitizer ({SanitizerFile})"));

    private static IEnumerable<Violation> BuildingTheSanitizer(SourceFile file) =>
        string.Equals(file.FileName, RootFile, StringComparison.Ordinal)
            ? []
            : file.Root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
                .Where(creation => creation.Type.ToString().Split('.')[^1] == "Sanitizer")
                .Select(creation => new Violation(file.Path, SourceFile.LineOf(creation), $"the sanitizer is built outside the composition root ({RootFile})"));
}
