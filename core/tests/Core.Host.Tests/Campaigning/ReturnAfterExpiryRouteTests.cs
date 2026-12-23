using System.Globalization;
using System.Net;
using Core.Host.Domains;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;
using static Core.Host.Tests.Campaigning.AssignmentCase;

namespace Core.Host.Tests.Campaigning;

/// <summary>Whoever annotates and whose grant ran out comes back by a new grant, given on the screen, after what they had was drawn again to who stayed.</summary>
[Trait("Category", "Database")]
public sealed class ReturnAfterExpiryRouteTests
{
    private const string GivenToTwo =
        "SELECT count(*)::text FROM (SELECT a.item_id FROM content.assignment a WHERE a.removed_at IS NULL GROUP BY a.item_id HAVING count(DISTINCT a.person_id) > 1) d";

    [DatabaseFact]
    public async Task WhoIsGrantedAgainAfterTheDrawAnnotatesAndHoldsNothingThatWentToAnother()
    {
        await using var world = await OpenAsync("0");
        await ExpireAsync(world);
        var (first, second) = (await LabelAsync(world, First), await LabelAsync(world, Second));

        var left = await world.GetAsync(ScreenPaths.CampaignAssignment);
        var drawn = await world.PostAsync(ScreenPaths.CampaignRedistribution, await ConfirmationAsync(world));
        var granted = await world.PostAsync(ScreenPaths.GrantNew, Granting());
        var back = await world.GetAsync(ScreenPaths.CampaignAssignment);

        Assert.Contains($"{first} não anota mais neste domínio", left.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.CampaignAssignment), (drawn.Status, drawn.Location));
        Assert.Equal(HttpStatusCode.SeeOther, granted.Status);
        Assert.StartsWith($"{ScreenPaths.Grants}?{GrantsScreen.GrantedKey}=", granted.Location, StringComparison.Ordinal);
        AssertRow(first, ["0", "0", "0", "Anota"], back.Page);
        AssertRow(second, ["3", "0", "0", "Anota"], back.Page);
        Assert.Equal("0", await world.ScalarAsync(GivenToTwo));
    }

    // The grant is only ever revoked, so its days are put in the past with the guard of the table off.
    private static Task ExpireAsync(ReversalScreensWorld world) => world.Submissions.Database.ExecuteAsSuperuserAsync(
        "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_only_revoked; "
        + "UPDATE public.domain_grant SET granted_at = now() - interval '2 days', expires_at = now() - interval '1 day' "
        + $"WHERE person_id = {ReversalScreensWorld.Annotator} AND domain_id = {SubmissionWorld.Domain}; "
        + "ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_only_revoked");

    private static KeyValuePair<string, string>[] Granting() =>
    [
        new(GrantRefusal.GranteeField, First),
        new(GrantRefusal.FunctionField, "Anotação"),
        new(GrantRefusal.UntilField, DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        new(GrantRefusal.PurposeField, "zqx-finalidade"),
        new(GrantRefusal.TermField, "ZQX-TERMO-1"),
    ];
}
