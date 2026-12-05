namespace Core.Tests.Architecture.CodeRules;

/// <summary>The screens have one way of telling that an answer is on its way (#818): the <c>WaitNotice</c> component, and no screen writes its paragraph by hand.</summary>
public sealed class WaitNoticeTests
{
    private const string WaitText = "data-wait-text";

    [Fact]
    public void OnlyTheWaitNoticeComponentWritesTheWaitingParagraph()
    {
        var screens = Path.Combine(SourceTree.CoreRoot, "src", "Core.Host", "Screens");

        var writers = Directory.EnumerateFiles(screens, "*.razor")
            .Where(path => File.ReadAllText(path).Contains(WaitText, StringComparison.Ordinal))
            .Select(Path.GetFileName);

        Assert.Equal(["WaitNotice.razor"], writers);
    }
}
