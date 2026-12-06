using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Platform.Sessions;

namespace Core.Host.Tests;

/// <summary>
/// The own account in the pattern of decision 0058 (issue 868): one primary action, "Trocar senha", the other actions after it and quieter, the sessions as the only panel, and what a change of
/// password does and what the e-mail is for folded under "Como funciona".
/// </summary>
public sealed class AccountScreenTextTests
{
    private static readonly DateTimeOffset Day = new(2026, 11, 30, 14, 0, 0, TimeSpan.Zero);

    /// <summary>This session and one other, so the page also offers to end the others.</summary>
    private static readonly SessionListing[] Sessions = [new("zqx-1", Day, Day.AddHours(2), Current: true, "zqx-a"), new("zqx-2", Day.AddDays(-1), Day, Current: false, "zqx-b")];

    [Fact]
    public async Task TheChangeOfPasswordIsTheOnePrimaryActionAndTheRulesAreFolded()
    {
        var page = await ScreenPattern.RenderAsync(typeof(AccountScreen), new Dictionary<string, object?> { ["Sessions"] = Sessions });

        var primary = Assert.Single(new Regex("<(?:a|button) [^>]*class=\"button button--primary\"[^>]*>([^<]*)<", RegexOptions.None, TimeSpan.FromSeconds(1)).Matches(page));
        Assert.Contains("Encerrar todas as outras", page, StringComparison.Ordinal);
        Assert.Equal("Trocar senha", primary.Groups[1].Value);
        Assert.Contains($"href=\"{ScreenPaths.AccountChange}\"", primary.Value, StringComparison.Ordinal);
        Assert.True(page.IndexOf("Trocar senha", StringComparison.Ordinal) < page.IndexOf("Ver ou mudar o e-mail", StringComparison.Ordinal));
        _ = Assert.Single(new Regex("class=\"panel\"", RegexOptions.None, TimeSpan.FromSeconds(1)).Matches(page));
        ScreenPattern.HasNoLead(page);
        ScreenPattern.IsFolded(page, "Trocar a senha encerra as suas outras sessões abertas.");
        ScreenPattern.IsFolded(page, "Só você e a administração técnica veem o e-mail.");
    }

    [Fact]
    public async Task TheCaptionOfTheSessionsHasAtMostNinetyCharacters()
    {
        var page = await ScreenPattern.RenderAsync(typeof(AccountScreen), new Dictionary<string, object?> { ["Sessions"] = Sessions });

        var caption = new Regex("<caption[^>]*>([^<]*)</caption>", RegexOptions.None, TimeSpan.FromSeconds(1)).Match(page);
        Assert.Equal("2 sessões abertas, da usada há menos tempo para a mais antiga. Horários em UTC.", caption.Groups[1].Value);
        Assert.InRange(caption.Groups[1].Value.Length, 1, 90);
    }
}
