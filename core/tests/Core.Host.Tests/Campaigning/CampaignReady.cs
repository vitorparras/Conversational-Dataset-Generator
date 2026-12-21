using System.Globalization;
using Core.Host.Campaigning;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Campaigning;

/// <summary>Three comments accepted, a second person who annotates and a taxonomy in force: what a campaign needs of the domain, and its declaration as the form sends it.</summary>
internal static class CampaignReady
{
    internal static async Task<List<KeyValuePair<string, string>>> OfAsync(ReversalScreensWorld world)
    {
        _ = await world.UnassignedAsync("comment", ("zqx um", null), ("zqx dois", null), ("zqx tres", null));
        await world.LoadTaxonomyAsync();
        var database = world.Submissions.Database;
        await database.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação')");
        var second = long.Parse(await world.ScalarAsync("SELECT id::text FROM public.person WHERE name = 'zqx-anotadora-b'"), CultureInfo.InvariantCulture);
        await SeededGrants.GrantAsync(database, second, SubmissionWorld.NameOf(SubmissionWorld.Domain), "Anotação");
        return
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
    }
}
