using System.Globalization;
using AngleSharp.Html.Dom;
using Core.Host.Screens;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;

namespace Core.Host.Tests.Custody;

/// <summary>
/// The panel of the custodians on the screen of the chain (#1261, A7): each guard with the name of use of who holds it and since when, or the mark that nobody was declared with the
/// command to run on the server; a guard not declared blocks nothing, and the screen without the registry shows no panel.
/// </summary>
public sealed class CustodiansPanelTests
{
    private const string Panel = "section[aria-labelledby=responsaveis-titulo]";
    private static readonly DateTimeOffset Since = new(2026, 12, 1, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task CustodyScreenSaysWhenARoleIsUndeclared()
    {
        using var page = await ShownAsync([new Custodian(CustodianRole.Key, "zqx-guardia", Since)]);
        var panel = page.QuerySelector(Panel);
        Assert.NotNull(panel);
        var rows = panel.QuerySelectorAll("tbody tr");

        Assert.Equal("Responsáveis", page.GetElementById("responsaveis-titulo")?.TextContent);
        Assert.Equal(
            [("Chave da reversão", "zqx-guardia"), ("Credencial de dono do banco", "Não declarado")],
            rows.Select(row => (row.QuerySelector("th")!.TextContent.Trim(), row.QuerySelectorAll("td")[0].TextContent.Replace("◷", string.Empty, StringComparison.Ordinal).Trim())));
        Assert.Equal("–", rows[1].QuerySelectorAll("td")[1].TextContent.Trim());
        Assert.Equal(Since.ToString("O", CultureInfo.InvariantCulture), rows[0].QuerySelectorAll("td")[1].QuerySelector("time")?.GetAttribute("datetime"));
        var notice = Assert.Single(panel.QuerySelectorAll("[role=status]"));
        Assert.Contains("falta declarar quem tem a credencial de dono do banco", notice.TextContent, StringComparison.Ordinal);
        Assert.Equal("declare-custodian --role database --person", notice.QuerySelector("code")?.TextContent);
        Assert.Equal("cadeia-verificar", Assert.Single(page.QuerySelectorAll(".button--primary")).Id);
    }

    [Fact]
    public async Task BothGuardsDeclaredShowNoNoticeAndNoRegistryShowsNoPanel()
    {
        using var declared = await ShownAsync([new Custodian(CustodianRole.Key, "zqx-guardia", Since), new Custodian(CustodianRole.Database, "zqx-dona", Since)]);
        using var without = await ShownAsync(custodians: null);

        Assert.Empty(declared.QuerySelector(Panel)!.QuerySelectorAll("[role=status]"));
        Assert.Contains("zqx-dona", declared.QuerySelector(Panel)!.TextContent, StringComparison.Ordinal);
        Assert.Null(without.QuerySelector(Panel));
    }

    private static Task<IHtmlDocument> ShownAsync(IReadOnlyList<Custodian>? custodians) => ScreenPattern.DocumentAsync(typeof(ChainScreen), new Dictionary<string, object?>
    {
        ["History"] = Array.Empty<RecordedVerification>(),
        ["Protection"] = "zqx-proteção",
        ["Custodians"] = custodians,
    });
}
