using System.Globalization;
using System.Text.RegularExpressions;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Campaigning;

/// <summary>Three comments accepted, a second person who annotates and a taxonomy in force: what a campaign needs of the domain, and its declaration as the page that reviews it sends it.</summary>
internal static partial class CampaignReady
{
    internal static async Task<List<KeyValuePair<string, string>>> OfAsync(ReversalScreensWorld world, string first = "zqx um")
    {
        _ = await world.UnassignedAsync("comment", (first, null), ("zqx dois", null), ("zqx tres", null));
        await world.LoadTaxonomyAsync();
        var database = world.Submissions.Database;
        await database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação')");
        var second = long.Parse(await world.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-anotadora-b'"), CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(database, second, SubmissionWorld.NameOf(SubmissionWorld.Domain), "Anotação");
        List<KeyValuePair<string, string>> typed =
        [
            new(CampaignTyped.FormField, "comment"),
            new(CampaignTyped.WhoField, ReversalScreensWorld.Annotator.ToString(CultureInfo.InvariantCulture)),
            new(CampaignTyped.WhoField, second.ToString(CultureInfo.InvariantCulture)),
            new(CampaignTyped.PairField, "50"),
            new(CampaignTyped.FloorField, "0,70"),
            new(CampaignTyped.RepeatField, "10"),
            new(CampaignTyped.DaysField, "14"),
            new(CampaignTyped.CountsField, CampaignTyped.Kinds),
            new(CampaignTyped.CountsField, CampaignTyped.Axes),
            new(CampaignTyped.SuggestionField, CampaignTyped.No),
            new(CampaignTyped.StopField, CampaignTyped.AllDecided),
        ];
        return await ReviewedAsync(world, typed);
    }

    /// <summary>What was typed with what the page that reviews it adds: the version in force and the items of the domain as they are now.</summary>
    internal static async Task<List<KeyValuePair<string, string>>> ReviewedAsync(ReversalScreensWorld world, IReadOnlyList<KeyValuePair<string, string>> typed)
    {
        var review = await world.PostAsync(ScreenPaths.CampaignReview, typed);
        return [.. typed, .. Shown().Matches(review.Page).Select(found => KeyValuePair.Create(found.Groups[1].Value, found.Groups[2].Value))];
    }

    [GeneratedRegex($"<input type=\"hidden\" name=\"({CampaignTyped.VersionField}|{CampaignTyped.ItemsField})\" value=\"([^\"]*)\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shown();
}
