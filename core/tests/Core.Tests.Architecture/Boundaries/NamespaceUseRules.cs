using Core.Tests.Architecture.CodeRules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>Where the types and members a file uses are declared, as the compiler binds them: an implicit using brings the network in without a line that says so.</summary>
internal static class NamespaceUseRules
{
    public static IReadOnlySet<string> UsedBy(IReadOnlyList<SourceFile> files)
    {
        var compilation = SourceCompilation.Of(files);
        return files.SelectMany(file => UsedIn(file, compilation.GetSemanticModel(file.Tree))).ToHashSet();
    }

    /// <summary>What did not bind, and so could be used without being seen.</summary>
    public static IEnumerable<string> Unbound(IReadOnlyList<SourceFile> files) =>
        SourceCompilation.Of(files).GetDiagnostics().Where(finding => finding.Severity == DiagnosticSeverity.Error).Select(finding => finding.ToString());

    private static IEnumerable<string> UsedIn(SourceFile file, SemanticModel model) =>
        file.Root.DescendantNodes().OfType<SimpleNameSyntax>()
            .Select(name => model.GetSymbolInfo(name).Symbol)
            .Where(symbol => symbol is not (null or INamespaceSymbol) && symbol.ContainingNamespace is not null)
            .Select(symbol => symbol!.ContainingNamespace.ToDisplayString());
}
