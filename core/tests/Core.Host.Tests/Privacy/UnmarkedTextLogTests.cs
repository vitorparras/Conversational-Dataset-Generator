using System.Text.RegularExpressions;
using Core.Host.Tests.Logging;

namespace Core.Host.Tests.Privacy;

/// <summary>
/// Redaction is a mechanism on the path of the log, not the discipline of whoever writes the call: text passed without any
/// classification, as a property or quoted by the template, reaches neither the console nor the file, and the field still
/// shows on the line, erased (issue #107, CA-3; requirement 021).
/// </summary>
[Collection("console")]
public sealed partial class UnmarkedTextLogTests
{
    [Fact]
    public void UnmarkedTextPassedToTheLogIsRedactedAnyway()
    {
        var marker = LogMarker.Fresh();
        var item = new UnclassifiedItem(marker);
        using var composed = new ComposedFile();

        var file = composed.TextWrittenBy(logger =>
        {
            logger.TextSeen(item);
            logger.TextQuoted(marker);
        });

        Assert.Empty(LogSweep.Leaks(new LogEvidence(marker, composed.ConsoleText, string.Empty, composed.Path, Since: null)));
        Assert.Contains(LogLines.Untimed(file), line => line.EndsWith("Sample[101] Item sem classificação Text=", StringComparison.Ordinal));
        Assert.Contains(LogLines.Untimed(file), line => QuotedAndErased().IsMatch(line));
    }

    [GeneratedRegex(@"Sample\[102\] Texto sem classificação:  [Tt]ext=$")]
    private static partial Regex QuotedAndErased();
}
