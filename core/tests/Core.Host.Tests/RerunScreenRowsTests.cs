using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Screens;
using Core.Persistence.Content.Rerun;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Core.Host.Tests;

/// <summary>
/// The table of the rerun screen by version (issue 931): the version in force is split into its items with no swap of names, which a rerun queues, and the ones with it, which it does
/// not; the rows that enter add up to the button.
/// </summary>
public sealed partial class RerunScreenRowsTests
{
    private const string Current = "zqx-versao-em-uso";
    private const string Older = "zqx-versao-anterior";

    [Fact]
    public async Task VersionInForceIsSplitAndTheRowsThatEnterAddUpToTheButton()
    {
        var page = await RenderAsync(new RerunSituation([new VersionItems(Older, 3, 3), new VersionItems(Current, 5, 2), new VersionItems(null, 1, 1)], null, null));

        Assert.Equal(
            [
                (Older, "3"),
                ($"{Current}, em uso, sem a troca de nomes", "2"),
                ($"{Current}, em uso, com a troca feita, não entra", "3"),
                ("Sem sanitização", "1"),
            ],
            RowsOf(page));
        Assert.Contains(">Reexecutar 6 itens</a>", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PartOfTheVersionInForceWithNoItemsHasNoRow()
    {
        var swapped = await RenderAsync(new RerunSituation([new VersionItems(Older, 1, 0), new VersionItems(Current, 4, 0)], null, null));
        var unswapped = await RenderAsync(new RerunSituation([new VersionItems(Current, 2, 2)], null, null));

        Assert.Equal([(Older, "1"), ($"{Current}, em uso, com a troca feita, não entra", "4")], RowsOf(swapped));
        Assert.Equal([($"{Current}, em uso, sem a troca de nomes", "2")], RowsOf(unswapped));
        Assert.Contains(">Reexecutar 2 itens</a>", unswapped, StringComparison.Ordinal);
    }

    private static List<(string Name, string Items)> RowsOf(string page) =>
        [.. Row().Matches(page).Select(row => (row.Groups[1].Value, row.Groups[2].Value))];

    private static async Task<string> RenderAsync(RerunSituation situation)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var given = new Dictionary<string, object?> { ["Domain"] = "zqx-domain-a", ["Current"] = Current, ["Situation"] = situation };
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<RerunScreen>(ParameterView.FromDictionary(given))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }

    [GeneratedRegex("<th data-header=\"Versão\" scope=\"row\" role=\"rowheader\" class=\"data-table__plain\">([^<]*)</th>\\s*"
        + "<td data-header=\"Itens\" role=\"cell\">([^<]*)</td>", RegexOptions.None, 1000)]
    private static partial Regex Row();
}
