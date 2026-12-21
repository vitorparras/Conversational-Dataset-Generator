using Microsoft.Playwright;

namespace Core.Host.Tests.Browser.Accessibility;

/// <summary>The size a target must have for a finger to reach it, by the minimum of WCAG 2.2, criterion 2.5.8.</summary>
internal static class TargetSize
{
    private const float Minimum = 24;

    internal static async Task AssertTallEnoughAsync(ILocator target)
    {
        var box = await target.BoundingBoxAsync() ?? throw new InvalidOperationException("The target is not on the page.");
        Assert.True(box.Height >= Minimum, $"The target is {box.Height} px tall, under {Minimum} px.");
    }
}
