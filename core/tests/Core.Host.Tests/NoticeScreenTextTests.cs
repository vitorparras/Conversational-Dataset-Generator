using Core.Host.Screens;
using Core.Persistence.People;

namespace Core.Host.Tests;

/// <summary>The screen of the notices in the pattern of decision 0058 (issue 879): no explaining paragraph, with notices and without.</summary>
public sealed class NoticeScreenTextTests
{
    [Fact]
    public async Task TheScreenHasNoExplainingParagraph()
    {
        var listed = await ScreenPattern.RenderAsync(typeof(NoticeScreen), new Dictionary<string, object?>
        {
            ["Notices"] = new PersonNotice[] { new(3, NoticeCode.DomainReadOnly, null, new DateTimeOffset(2026, 12, 1, 14, 30, 0, TimeSpan.Zero)) },
        });
        var empty = await ScreenPattern.RenderAsync(typeof(NoticeScreen), new Dictionary<string, object?> { ["Notices"] = Array.Empty<PersonNotice>() });

        ScreenPattern.HasNoLead(listed);
        ScreenPattern.HasNoLead(empty);
    }
}
