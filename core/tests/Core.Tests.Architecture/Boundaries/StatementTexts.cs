using Core.Tests.Architecture.CodeRules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// The texts the code writes, for a rule that judges a statement by the text the whole expression has, not by each piece: what is joined with <c>+</c> or interpolated is read as one,
/// and a constant name as its value.
/// </summary>
internal static class StatementTexts
{
    private static readonly SyntaxKind[] TextKinds =
    [
        SyntaxKind.StringLiteralExpression, SyntaxKind.Utf8StringLiteralExpression, SyntaxKind.InterpolatedStringExpression,
        SyntaxKind.AddExpression, SyntaxKind.ParenthesizedExpression,
    ];

    // What stands for a part of the text that is only known when the code runs; no word of a statement matches it.
    private const string Unknown = "\u0001";

    /// <summary>Every string expression in the files, taken whole, with the file and the line it starts at.</summary>
    public static IEnumerable<(string Path, int Line, string Text)> In(IEnumerable<SourceFile> files)
    {
        var all = files.ToList();
        var compilation = SourceCompilation.Of(all);
        return all.SelectMany(file => TextsOf(file, compilation.GetSemanticModel(file.Tree)));
    }

    private static IEnumerable<(string Path, int Line, string Text)> TextsOf(SourceFile file, SemanticModel model) =>
        file.Root.DescendantNodes().OfType<ExpressionSyntax>().Where(IsWholeText).Select(expression => (file.Path, SourceFile.LineOf(expression), TextOf(expression, model)));

    // The outermost expression of a text: a literal, an interpolation, a sum or a parenthesis that no other sum, parenthesis or interpolation holds.
    private static bool IsWholeText(SyntaxNode expression) => IsText(expression) && !IsPartOfText(expression.Parent);

    private static bool IsText(SyntaxNode expression) => TextKinds.Contains(expression.Kind());

    private static bool IsPartOfText(SyntaxNode? parent) =>
        parent is InterpolationSyntax or ParenthesizedExpressionSyntax || (parent is not null && parent.IsKind(SyntaxKind.AddExpression));

    // The constant value the compiler gives the expression, when it has one; otherwise the pieces put together, each part that only the run knows left as unknown.
    private static string TextOf(SyntaxNode expression, SemanticModel model)
    {
        var constant = model.GetConstantValue(expression);
        if (constant.HasValue && constant.Value is string whole)
        {
            return whole;
        }

        return expression switch
        {
            LiteralExpressionSyntax utf8 when utf8.IsKind(SyntaxKind.Utf8StringLiteralExpression) => utf8.Token.ValueText,
            ParenthesizedExpressionSyntax parenthesized => TextOf(parenthesized.Expression, model),
            BinaryExpressionSyntax sum when sum.IsKind(SyntaxKind.AddExpression) => TextOf(sum.Left, model) + TextOf(sum.Right, model),
            InterpolatedStringExpressionSyntax interpolated => string.Concat(interpolated.Contents.Select(part => PartOf(part, model))),
            _ => Unknown,
        };
    }

    private static string PartOf(InterpolatedStringContentSyntax part, SemanticModel model) => part switch
    {
        InterpolatedStringTextSyntax text => text.TextToken.ValueText,
        InterpolationSyntax hole => TextOf(hole.Expression, model),
        _ => Unknown,
    };
}
