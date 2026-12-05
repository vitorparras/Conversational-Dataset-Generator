using System.Text.RegularExpressions;

namespace Core.Tests.Architecture.CodeRules;

/// <summary>The screens have one way of telling that an answer is on its way (#818): the <c>WaitNotice</c> component, and no screen writes its paragraph by hand.</summary>
public sealed partial class WaitNoticeTests
{
    [Fact]
    public void OnlyTheWaitNoticeComponentWritesTheWaitingParagraph()
    {
        var screens = Path.Combine(SourceTree.CoreRoot, "src", "Core.Host", "Screens");

        var writers = Directory.EnumerateFiles(screens, "*.razor", SearchOption.AllDirectories)
            .Where(path => WaitMarks().IsMatch(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(screens, path));

        Assert.Equal(["WaitNotice.razor"], writers);
    }

    /// <summary>The marks of the waiting paragraph: the text the client layer shows, or the class among others, in either quote and with spaces around the sign.</summary>
    [GeneratedRegex("""data-wait-text|\bclass\s*=\s*(["'])[^"']*(?<![\w-])wait(?![\w-])[^"']*\1""")]
    private static partial Regex WaitMarks();
}
