using Core.Tests.Architecture.CodeRules;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>The identifier of each log message of the core, as its <c>LoggerMessage</c> attribute writes it, so that a line of the log names one message only.</summary>
internal static class LogEventIdRules
{
    /// <summary>Every identifier written by more than one message, with the files that write it.</summary>
    public static IReadOnlyList<string> Repeated(IEnumerable<SourceFile> files) =>
        [.. files
            .SelectMany(file => file.Root.DescendantNodes().OfType<AttributeSyntax>().Where(IsLoggerMessage).Select(attribute => (Id: IdOf(attribute), File: Relative(file.Path))))
            .Where(message => message.Id is not null)
            .GroupBy(message => message.Id)
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(", ", group.Select(message => message.File).Order(StringComparer.Ordinal))}")
            .Order(StringComparer.Ordinal)];

    private static bool IsLoggerMessage(AttributeSyntax attribute) => attribute.Name.ToString() is "LoggerMessage" or "LoggerMessageAttribute";

    private static string? IdOf(AttributeSyntax attribute) =>
        attribute.ArgumentList?.Arguments
            .FirstOrDefault(argument => argument.NameEquals?.Name.Identifier.ValueText == "EventId" || (argument.NameEquals is null && argument.NameColon is null))
            ?.Expression.ToString();

    private static string Relative(string path) => Path.GetRelativePath(SourceTree.CoreRoot, path).Replace('\\', '/');
}
