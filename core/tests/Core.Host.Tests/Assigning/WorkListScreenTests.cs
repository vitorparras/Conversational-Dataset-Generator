using Core.Host.Screens;

namespace Core.Host.Tests.Assigning;

/// <summary>What the list says to who comes from recording an annotation, and that it says nothing to who comes from anywhere else.</summary>
public sealed class WorkListScreenTests
{
    [Theory]
    [InlineData(null, false, false)]
    [InlineData(WorkListScreen.Outcome.Now, true, false)]
    [InlineData(WorkListScreen.Outcome.Before, false, true)]
    public async Task ListSaysWhatBecameOfTheAnnotationJustSent(WorkListScreen.Outcome? recorded, bool now, bool before)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(WorkListScreen), new Dictionary<string, object?> { [nameof(WorkListScreen.Recorded)] = recorded });

        var said = page.Body!.TextContent;
        Assert.Equal((now, before), (said.Contains(WorkListScreen.RecordedNow, StringComparison.Ordinal), said.Contains(WorkListScreen.RecordedBefore, StringComparison.Ordinal)));
    }
}
