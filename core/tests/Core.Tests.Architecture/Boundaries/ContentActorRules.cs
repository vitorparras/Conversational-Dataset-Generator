using Core.Tests.Architecture.CodeRules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// The domain of a content transaction is given by the database only to the actor declared with it, so no domain is declared without the actor: the name of the setting that
/// carries the domain is written only in <c>ContentTransaction</c>, and there every text that names it names the setting of the actor too.
/// </summary>
internal static class ContentActorRules
{
    private const string Domain = "app.domain";
    private const string Actor = "app.actor";
    private const string Owner = "/Core.Persistence/Content/ContentTransaction.cs";

    private static readonly SyntaxKind[] TextKinds =
    [
        SyntaxKind.StringLiteralToken, SyntaxKind.InterpolatedStringTextToken,
        SyntaxKind.SingleLineRawStringLiteralToken, SyntaxKind.MultiLineRawStringLiteralToken,
    ];

    /// <summary>Every text that names the domain outside the transaction, and every one in it that names the domain without the actor.</summary>
    public static IEnumerable<Violation> Check(IEnumerable<SourceFile> files) => files.SelectMany(Findings);

    private static IEnumerable<Violation> Findings(SourceFile file)
    {
        var isOwner = file.Path.Replace(Path.DirectorySeparatorChar, '/').EndsWith(Owner, StringComparison.Ordinal);
        return file.Root.DescendantTokens()
            .Where(token => TextKinds.Contains(token.Kind()) && token.ValueText.Contains(Domain, StringComparison.OrdinalIgnoreCase))
            .Select(token => (token, Reason: ReasonOf(token, isOwner)))
            .Where(found => found.Reason is not null)
            .Select(found => new Violation(file.Path, found.token.GetLocation().GetLineSpan().StartLinePosition.Line + 1, found.Reason!));
    }

    private static string? ReasonOf(SyntaxToken token, bool isOwner)
    {
        if (!isOwner)
        {
            return "the setting that carries the domain is named only in ContentTransaction, which declares the actor with it";
        }

        return token.ValueText.Contains(Actor, StringComparison.OrdinalIgnoreCase) ? null : "a declaration of the domain declares the actor in the same statement";
    }
}
