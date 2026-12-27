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

    private static Regex Pattern(string text) => new(text, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static Task<string> ShownAsync(ServiceState service = ServiceState.Available, int? attempt = null)
    {
        var checks = new[]
        {
            CheckResult.Passed("Banco de dados", "a versão do esquema confere", "Database:Connection"),
            CheckResult.Failed("Chave mestra", "a chave não foi achada", "MasterKey:Path"),
        };
        var state = new StatusResponse(true, false, RecognizerKind.Http, service, attempt, At, checks, new Installation(InstallationKind.Real),
            new AuditComparisonStatus(AuditComparisonResult.Agreed, At, 0, 0, []), "O último selo tem mais de 48 horas: emita e confirme um novo.");
        var versions = new VersionReport(new BuildInfo(VersionValue.Present("0.9.0"), VersionValue.Present("aec931b7"), WorkingTree.Clean));
        return ScreenPattern.RenderAsync(typeof(SystemStateScreen), new Dictionary<string, object?> { ["State"] = state, ["Versions"] = versions, ["SealLink"] = true });
    }
}
