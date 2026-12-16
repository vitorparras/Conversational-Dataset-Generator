using Core.Host.Screens;
using Core.Persistence.Content.Glossary;

namespace Core.Host.Tests.Annotation;

/// <summary>The list of the doubts rendered as the server renders it, before any route: what each one shows, where it leads, and what is said when there is none or they were not read.</summary>
public sealed class DoubtListTests
{
    private static readonly DateTimeOffset Before = new(2026, 12, 1, 22, 30, 0, TimeSpan.FromHours(-3));
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EachDoubtShowsItsTermItemAndDateAndLeadsToTheFormByItsNumber()
    {
        var page = await RenderAsync([new("zqxalfa", [new(9, 31, Now), new(4, 12, Before)]), new("zqxbeta", [new(5, 13, Before)])]);

        Assert.Equal(2, page.Split("<li>").Length - 1);
        Assert.Matches("<h3>zqxalfa</h3>[^~]*2 registros; o último no item 31, em <time [^>]+>10/12/2026[^~]*href=\"/glossario\\?duvida=9\">Registrar verbete de “zqxalfa”</a>", page);
        Assert.Matches("<h3>zqxbeta</h3>[^~]*Item 13, em <time [^>]+>02/12/2026[^~]*href=\"/glossario\\?duvida=5\">Registrar verbete de “zqxbeta”</a>", page);
    }

    [Fact]
    public async Task ListWithoutADoubtIsNotAListThatWasNotRead()
    {
        var none = await RenderAsync([]);
        var unread = await RenderAsync(null);

        Assert.Contains("Nenhuma dúvida aberta.", none, StringComparison.Ordinal);
        Assert.DoesNotContain(DoubtList.Unread, none, StringComparison.Ordinal);
        Assert.Contains(DoubtList.Unread, unread, StringComparison.Ordinal);
        Assert.DoesNotContain("Nenhuma dúvida aberta.", unread, StringComparison.Ordinal);
    }

    private static Task<string> RenderAsync(IReadOnlyList<GlossaryDoubt>? open) =>
        ScreenPattern.RenderAsync(typeof(DoubtList), new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(DoubtList.Shown)] = new DoubtList.View(open, Asked: null) });
}
