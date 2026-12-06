using Microsoft.Playwright;

namespace Core.Host.Tests.Browser.Screens;

/// <summary>
/// The interval of the sections without a border, read in the page as the browser draws it: every piece after the first stands at the interval of a panel, so that a screen that sets its
/// own margin, or a style that drops the rule, shows here and not only on a capture.
/// </summary>
internal static class SectionSpacing
{
    private const string Gaps = """
        () => {
          const probe = document.body.appendChild(document.createElement('div'));
          probe.style.marginTop = 'var(--space-4)';
          const interval = getComputedStyle(probe).marginTop;
          probe.remove();
          return [...document.querySelectorAll('main section:not(.panel) > * + *')]
            .map((piece) => `${piece.tagName.toLowerCase()}.${piece.className}: ${getComputedStyle(piece).marginTop} of ${interval}`);
        }
        """;

    /// <summary>Fails unless the page has a section without a border and each of its pieces after the first stands at the interval of a panel, which is never nothing.</summary>
    public static async Task AssertAtTheIntervalOfAPanelAsync(IPage page)
    {
        var gaps = await page.EvaluateAsync<string[]>(Gaps);

        Assert.NotEmpty(gaps);
        Assert.All(gaps, gap => Assert.Matches(@": ([1-9][0-9.]*px) of \1$", gap));
    }
}
