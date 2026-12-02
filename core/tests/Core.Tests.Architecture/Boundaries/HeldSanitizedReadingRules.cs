using Core.Tests.Architecture.CodeRules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// The sanitized text of an item not cleared is told withheld to every reading (contracts of phase 004), and only the rerun opens it, of the item it holds and only to compare it: only the
/// source of the rerun names the reading of the held item, and only the reader names its statement. A file is known by its project and folders, not by its name alone, and a name written
/// in a text counts as named, as a lookup by name or by reflection would use it.
/// </summary>
internal static class HeldSanitizedReadingRules
{
    private const string Reading = "ReadHeldSanitizedAsync";
    private const string Statement = "ReadHeldSanitizedText";

    private static readonly string[] ReadingFiles = ["Core.Persistence/Content/Rerun/RerunItemSource.cs"];
    private static readonly string[] StatementFiles = ["Core.Persistence/Content/Reading/ProtectedContentReader.cs", "Core.Persistence/Content/ContentQueries.Rerun.cs"];

    /// <summary>Every mention of the reading of the held item outside the source of the rerun, and of its statement outside the reader.</summary>
    public static IEnumerable<Violation> Check(IEnumerable<SourceFile> files) =>
        files.SelectMany(file => Naming(file, (Reading, ReadingFiles)).Concat(Naming(file, (Statement, StatementFiles))))
            .OrderBy(violation => violation.File, StringComparer.Ordinal)
            .ThenBy(violation => violation.Line);

    private static IEnumerable<Violation> Naming(SourceFile file, (string Name, string[] Allowed) member) =>
        Array.Exists(member.Allowed, allowed => Is(file, allowed))
            ? []
            : file.Root.DescendantNodes().Where(node => Names(node, member.Name))
                .Select(node => new Violation(file.Path, SourceFile.LineOf(node), $"{member.Name} is named outside {string.Join(" and ", member.Allowed)}"));

    // The path ends with the project, the folders and the name allowed, so that a file of the same name elsewhere is not allowed.
    private static bool Is(SourceFile file, string allowed) => file.Path.Replace('\\', '/').EndsWith("/" + allowed, StringComparison.Ordinal);

    private static bool Names(SyntaxNode node, string name) => node switch
    {
        IdentifierNameSyntax identifier => string.Equals(identifier.Identifier.ValueText, name, StringComparison.Ordinal),
        LiteralExpressionSyntax text when text.IsKind(SyntaxKind.StringLiteralExpression) || text.IsKind(SyntaxKind.Utf8StringLiteralExpression) =>
            text.Token.ValueText.Contains(name, StringComparison.Ordinal),
        InterpolatedStringTextSyntax text => text.TextToken.ValueText.Contains(name, StringComparison.Ordinal),
        _ => false,
    };
}
