using System.Text.RegularExpressions;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Supervision;
using Core.Platform;
using Core.Platform.Startup;
using Core.Platform.Versions;

namespace Core.Host.Tests;

/// <summary>
/// The screen of the state of the system in the pattern of decision 0058 (issue 893): no explaining paragraph and no panels, the seal as the one primary action when it is late, and when the
/// checks ran said with their count.
/// </summary>
public sealed class SystemStateScreenTextTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 14, 30, 0, TimeSpan.Zero);

    private const string Happened = "O que aconteceu";
    private const string NotBack = "tentativas de religar acabaram";

    [Fact]
    public async Task TheSealIsThePrimaryActionAndTheScreenHasNoPanel()
    {
        var page = await ShownAsync();

        ScreenPattern.HasNoLead(page);
        Assert.DoesNotContain("class=\"panel", page, StringComparison.Ordinal);
        _ = Assert.Single(Pattern("button--primary").Matches(page));
        Assert.Matches(Pattern("<div class=\"actions\">\\s*<a id=\"selo-estado\" class=\"button button--primary\""), page);
        foreach (var title in new[] { "agora-titulo", "conferencias-titulo", "versoes-titulo" })
        {
            Assert.Matches(Pattern($"<section aria-labelledby=\"{title}\">\\s*<h2 id=\"{title}\">"), page);
        }
    }

    [Fact]
    public async Task WhenTheChecksRanIsSaidWithTheirCountAndTheRestIsFolded()
    {
        var page = await ShownAsync();

        Assert.Matches(Pattern("<p>1 de 2 passaram, em <time [^>]+>[^<]+</time>\\.</p>"), page);
        ScreenPattern.IsFolded(page, "O serviço de linguagem e a comparação do registro mostram o estado de agora.");
    }

    [Theory]
    [InlineData(2, "Religando, tentativa 2 de 3")]
    [InlineData(null, "Religando")]
    public async Task ServiceBeingStartedAgainIsSaidWithTheAttempt(int? attempt, string said)
    {
        var page = await ShownAsync(ServiceState.Restarting, attempt);

        Assert.Matches(Pattern($">\\s*{said}\\s*<"), page);
    }

    [Fact]
    public async Task ServiceThatCameBackInNoAttemptTellsToRestartTheCore()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(SystemStateScreen), Given(ServiceState.Unavailable, null, new LastRestart(At, BackAt: null, 3)));

        const string Told = "O serviço de linguagem caiu e as 3 tentativas de religar acabaram. Reinicie o núcleo.";
        var region = page.QuerySelector($"#{SystemStateScreen.NowId}")!;
        Assert.EndsWith(Told, region.QuerySelector(".notice--error p")!.TextContent, StringComparison.Ordinal);
        Assert.Empty(region.QuerySelectorAll("[role=alert], [role=status], [aria-live], [data-live]"));
        Assert.EndsWith(Told, page.QuerySelector($"#{SystemStateScreen.LiveId}[data-live][role=status]")!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(Happened, page.Body!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ServiceThatCameBackSaysWhenAndInWhichAttemptUnderAFold()
    {
        var page = await ShownAsync(ServiceState.Available, ended: new LastRestart(At, At.AddMinutes(1), 2));

        ScreenPattern.IsFoldedUnder(page, Happened, "O serviço de linguagem caiu em ");
        Assert.Matches(Pattern("caiu em <time [^>]+>01/12/2026\\sàs\\s14:30\\sUTC</time> e voltou em <time [^>]+>01/12/2026\\sàs\\s14:31\\sUTC</time>, na tentativa 2\\."), page);
        Assert.DoesNotContain(NotBack, page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Available", false)]
    [InlineData("Unavailable", false)]
    [InlineData("Unavailable", true)]
    [InlineData("Restarting", true)]
    public async Task ServiceStillExpectedOrNeverLostSaysNeither(string service, bool cameBackBefore)
    {
        var page = await ShownAsync(Enum.Parse<ServiceState>(service), ended: cameBackBefore ? new LastRestart(At, At.AddMinutes(1), 2) : null);

        Assert.DoesNotContain(NotBack, page, StringComparison.Ordinal);
        Assert.DoesNotContain(Happened, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SituationIsARegionTheLinkAsksAgainAndTheServiceIsSaidOutsideIt()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(SystemStateScreen), Given(ServiceState.Restarting, 2, null));

        var region = page.QuerySelector($"#{SystemStateScreen.NowId}[data-region]")!;
        var refresh = region.QuerySelector($"a#{SystemStateScreen.RefreshId}")!;
        Assert.Equal((ScreenPaths.State, SystemStateScreen.NowId, $"#{SystemStateScreen.RefreshId}"), (refresh.GetAttribute("href"), refresh.GetAttribute("data-swap"), region.GetAttribute("data-focus")));
        Assert.NotNull(region.QuerySelector("#agora-titulo"));
        Assert.NotNull(region.QuerySelector("#versoes-titulo"));
        Assert.Null(region.QuerySelector("[data-live]"));
        Assert.Equal("Serviço de linguagem: Religando, tentativa 2 de 3.", page.QuerySelector($"#{SystemStateScreen.LiveId}[data-live][role=status]")!.TextContent);
    }

    private static Regex Pattern(string text) => new(text, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static Task<string> ShownAsync(ServiceState service = ServiceState.Available, int? attempt = null, LastRestart? ended = null) =>
        ScreenPattern.RenderAsync(typeof(SystemStateScreen), Given(service, attempt, ended));

    private static Dictionary<string, object?> Given(ServiceState service, int? attempt, LastRestart? ended)
    {
        var checks = new[]
        {
            CheckResult.Passed("Banco de dados", "a versão do esquema confere", "Database:Connection"),
            CheckResult.Failed("Chave mestra", "a chave não foi achada", "MasterKey:Path"),
        };
        var state = new StatusResponse(true, false, RecognizerKind.Http, service, attempt, At, checks, new Installation(InstallationKind.Real),
            new AuditComparisonStatus(AuditComparisonResult.Agreed, At, 0, 0, []), "O último selo tem mais de 48 horas: emita e confirme um novo.");
        var versions = new VersionReport(new BuildInfo(VersionValue.Present("0.9.0"), VersionValue.Present("aec931b7"), WorkingTree.Clean));
        return new() { ["State"] = state, ["Versions"] = versions, ["SealLink"] = true, [nameof(SystemStateScreen.LastRestart)] = ended };
    }
}
