using Core.Persistence.Content.Writing;

namespace Core.Persistence.Tests.Content;

/// <summary>The sanitization of an item, shown in a log or a failure, gives its version and its counts and never a word of the text nor the trail back to the raw one.</summary>
public sealed class ItemSanitizationTextTests
{
    private const string Text = "ZQXNOVO texto novo";
    private const string Trail = /*lang=json*/ """{"raw":20,"steps":[["ZQXRASTRO"]]}""";

    [Fact]
    public void TheSanitizationOfAnItemShowsNeitherTheTextNorTheTrail()
    {
        var shown = new ItemSanitization { Text = Text, Version = RerunCase.Target, Steps = RerunCase.TargetSteps, Trail = Trail, Counts = [1, 0], Untreated = [0, 2] }.ToString();

        Assert.DoesNotContain("ZQX", shown, StringComparison.Ordinal);
        Assert.Contains(RerunCase.Target, shown, StringComparison.Ordinal);
        Assert.Equal($"ItemSanitization {{ Version = {RerunCase.Target}, Counts = 1, 0, Untreated = 0, 2 }}", shown);
    }
}
