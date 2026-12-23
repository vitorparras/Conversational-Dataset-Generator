using System.Net;
using System.Text.RegularExpressions;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;

namespace Core.Host.Tests.Campaigning;

/// <summary>A campaign of two people opened by the screen, and what the tests of its assignment send to the pages and read in them.</summary>
internal static class AssignmentCase
{
    internal const string First = "zqx-active";
    internal const string Second = "zqx-anotadora-b";

    /// <summary>Three comments between two people, drawn with the percentage of pairs given.</summary>
    internal static async Task<ReversalScreensWorld> OpenAsync(string pairs)
    {
        var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
        typed.RemoveAll(field => field.Key == CampaignTyped.PairField);
        typed.Add(new(CampaignTyped.PairField, pairs));
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Campaign, typed)).Status);
        return world;
    }

    /// <summary>The fields as the page of the confirmation gives them, the division it shows among them.</summary>
    internal static async Task<List<KeyValuePair<string, string>>> ConfirmationAsync(ReversalScreensWorld world)
    {
        var page = (await world.GetAsync(ScreenPaths.CampaignRedistribution)).Page;
        return
        [
            new(RedistributionScreen.CampaignField, await CampaignAsync(world)),
            new(RedistributionScreen.DivisionField, HiddenOf(RedistributionScreen.DivisionField, page)),
            new(RedistributionScreen.DrawsField, HiddenOf(RedistributionScreen.DrawsField, page)),
        ];
    }

    internal static string HiddenOf(string field, string page) =>
        Regex.Match(page, $"name=\"{field}\" value=\"([^\"]*)\"", RegexOptions.None, TimeSpan.FromSeconds(1)).Groups[1].Value;

    internal static Task<string> CampaignAsync(ReversalScreensWorld world) => world.ScalarAsync("SELECT max(id)::text FROM content.campaign");

    internal static Task<string> LabelAsync(ReversalScreensWorld world, string name) =>
        world.ScalarAsync($"SELECT m.label FROM content.campaign_person m JOIN public.person p ON p.id = m.person_id WHERE p.name = '{name}'");

    internal static void AssertRow(string label, string[] cells, string page) =>
        Assert.Matches($">{label}</th>\\s*{string.Join("\\s*", cells.Select(cell => $"<td[^>]*>(<span[^>]*>)*[^<]*(</span>)?{cell}(</span>)?</td>"))}", page);
}
