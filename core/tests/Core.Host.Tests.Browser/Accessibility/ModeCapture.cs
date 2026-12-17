using Microsoft.Playwright;

namespace Core.Host.Tests.Browser.Accessibility;

/// <summary>
/// The photographs of a screen in each setting of the system, for whoever reviews the design. They are made only when the variable names a folder, as the browser job of the CI does to keep
/// them as its artifact. A photograph that fails is a warning and never the failure of the test: it proves nothing of the screen.
/// </summary>
internal static class ModeCapture
{
    public const string Variable = "SCREEN_CAPTURES";

    public static Task SaveAsync(IPage page, MediaMode mode, string screen) => SaveAsync(page, mode.Slug, screen);

    public static async Task SaveAsync(IPage page, string slug, string screen)
    {
        var folder = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        await WriteAsync(page, folder, $"{screen}-{slug}.png");
    }

    internal static async Task WriteAsync(IPage page, string folder, string file)
    {
        try
        {
            _ = Directory.CreateDirectory(folder);
            _ = await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(folder, file),
                FullPage = true,
                Animations = ScreenshotAnimations.Disabled,
            });
        }
        catch (Exception failure) when (failure is PlaywrightException or TimeoutException or IOException or UnauthorizedAccessException)
        {
            TestContext.Current.AddWarning($"The photograph {file} was not saved: {failure.Message}");
        }
    }
}
