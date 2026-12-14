using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>
/// A form that carries the domain of its page (<c>PageDomain</c>) posts as a plain form, never as multipart: the gate reads the domain of the page only from a plain form, since a
/// multipart body is read as a stream by its own route, and a multipart form with the field would be done in whatever domain the person works in now.
/// </summary>
internal static class PageDomainFormRules
{
    private const string ComponentExtension = ".razor";
    private const string PageDomain = "<PageDomain";
    private const string Multipart = "multipart/form-data";

    /// <summary>Every component that draws the domain of its page and also posts multipart, at the line of the multipart.</summary>
    public static IEnumerable<Violation> Check(IEnumerable<SourceFile> files) =>
        files.Where(file => string.Equals(Path.GetExtension(file.Path), ComponentExtension, StringComparison.Ordinal)
                && file.Text.Contains(PageDomain, StringComparison.Ordinal) && file.Text.Contains(Multipart, StringComparison.Ordinal))
            .Select(file => new Violation(file.Path, LineOf(file.Text, file.Text.IndexOf(Multipart, StringComparison.Ordinal)),
                "a form with the domain of its page posts multipart, which the gate does not read for the domain; post it as a plain form"))
            .OrderBy(violation => violation.File, StringComparer.Ordinal);

    /// <summary>The components that draw the domain of their page.</summary>
    public static IEnumerable<string> Carrying(IEnumerable<SourceFile> files) =>
        files.Where(file => string.Equals(Path.GetExtension(file.Path), ComponentExtension, StringComparison.Ordinal) && file.Text.Contains(PageDomain, StringComparison.Ordinal))
            .Select(file => file.FileName)
            .Order(StringComparer.Ordinal);

    private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;
}
