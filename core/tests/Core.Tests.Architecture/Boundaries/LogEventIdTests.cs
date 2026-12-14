using Core.Tests.Architecture.CodeRules;

namespace Core.Tests.Architecture.Boundaries;

/// <summary>Each log message of the core has an identifier of its own.</summary>
public sealed class LogEventIdTests
{
    [Fact]
    public void EveryLogMessageOfTheCoreHasAnIdentifierOfItsOwn()
    {
        var repeated = LogEventIdRules.Repeated(SourceTree.ProductionFiles());

        Assert.Empty(repeated);
    }

    [Fact]
    public void TwoMessagesWithTheSameIdentifierAreReported()
    {
        var first = Message("ZqxFirstLogMessages.cs", "[LoggerMessage(EventId = 900, Level = LogLevel.Warning, Message = \"zqx\")]");
        var second = Message("ZqxSecondLogMessages.cs", "[LoggerMessage(\n        EventId = 900,\n        Level = LogLevel.Error,\n        Message = \"zqx\")]");
        var third = Message("ZqxThirdLogMessages.cs", "[LoggerMessage(901, LogLevel.Information, \"zqx\")]");

        var repeated = LogEventIdRules.Repeated([first, second, third]);

        Assert.Equal(["900: src/Core.Host/ZqxFirstLogMessages.cs, src/Core.Host/ZqxSecondLogMessages.cs"], repeated);
    }

    private static SourceFile Message(string file, string attribute) =>
        SourceFile.FromText(
            Path.Combine(SourceTree.CoreRoot, "src", "Core.Host", file),
            $"namespace Fixtures;\n\ninternal static partial class Zqx\n{{\n    {attribute}\n    internal static partial void Logged(this ILogger log);\n}}\n");
}
