namespace Core.Tests.Architecture.CodeRules;

/// <summary>The screens have one way of telling that an answer is on its way (#818): the <c>WaitNotice</c> component, and no screen writes its paragraph by hand.</summary>
public sealed class WaitNoticeTests
{
    /// <summary>The marks of the waiting paragraph: its class and the text the client layer shows.</summary>
    private static readonly string[] WaitMarks = ["data-wait-text", "class=\"wait\""];

    [Fact]
    public void OnlyTheWaitNoticeComponentWritesTheWaitingParagraph()
    {
        var screens = Path.Combine(SourceTree.CoreRoot, "src", "Core.Host", "Screens");

        var writers = Directory.EnumerateFiles(screens, "*.razor")
            .Where(path => Array.Exists(WaitMarks, mark => File.ReadAllText(path).Contains(mark, StringComparison.Ordinal)))
            .Select(Path.GetFileName);

        Assert.Equal(["WaitNotice.razor"], writers);
    }
}
