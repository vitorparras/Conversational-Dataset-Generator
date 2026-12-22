using System.Globalization;
using System.Net;
using Core.Host.Campaigning;
using Core.Host.Endpoints;
using Core.Host.Screens;
using Core.Host.Tests.Submissions;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Campaigning;

/// <summary>
/// The assignment of a campaign behind the real gates and the real routes: only the curation of the domain reaches it, by code and with no name, what somebody left is drawn again only after a
/// confirmation, and the name behind a code comes with the record of who asked or does not come.
/// </summary>
[Trait("Category", "Database")]
public sealed class AssignmentRouteTests
{
    private const string Missing = "/zqx-nao-existe-1360";
    private const string First = "zqx-active";
    private const string Second = "zqx-anotadora-b";
    private const string Lookups =
        "SELECT coalesce(string_agg(concat_ws('|', e.actor_person_id, e.item_id, m.label, e.occurred_at > now() - interval '1 minute'), ',' ORDER BY e.sequence), '') "
        + "FROM public.custody_event e JOIN content.campaign_person m ON m.campaign_id = e.item_id AND 'pessoa/' || m.person_id = e.reference WHERE e.step = 'campaign_label_read'";
    private const string Draws = "SELECT count(*)::text FROM public.custody_event WHERE step = 'campaign_redistributed'";
    private const string InForce = "SELECT count(*)::text FROM content.assignment a JOIN public.person p ON p.id = a.person_id WHERE a.removed_at IS NULL AND a.passage = 1 AND p.name = 'zqx-anotadora-b'";

    [DatabaseFact]
    public async Task AssignmentShowsLabelsAndNoName()
    {
        await using var world = await OpenAsync("100");
        await SeededGrants.RevokeAsync(world.Submissions.Database, ReversalScreensWorld.Annotator, SubmissionWorld.NameOf(SubmissionWorld.Domain));
        var (first, second) = (await LabelAsync(world, First), await LabelAsync(world, Second));

        var shown = await world.GetAsync(ScreenPaths.CampaignAssignment);
        var confirming = await world.GetAsync(ScreenPaths.CampaignRedistribution);
        var asking = await world.GetAsync(ScreenPaths.CampaignCodeOf(first));

        Assert.All([shown, confirming, asking], answer =>
        {
            Assert.Equal(HttpStatusCode.OK, answer.Status);
            Assert.DoesNotContain(First, answer.Page, StringComparison.Ordinal);
            Assert.DoesNotContain(Second, answer.Page, StringComparison.Ordinal);
        });
        Assert.Contains("3 itens, 3 em dupla, repartidos por sorteio", shown.Page, StringComparison.Ordinal);
        AssertRow(first, ["3", "3", "0", "Saiu"], shown.Page);
        AssertRow(second, ["3", "3", "0", "Anota"], shown.Page);
        Assert.Contains($"{first} não anota mais neste domínio e deixou 3 itens.", shown.Page, StringComparison.Ordinal);
        Assert.Contains("3 itens ficam sem par ou sem leitura", shown.Page, StringComparison.Ordinal);
        Assert.Contains($"<code>{await world.ScalarAsync("SELECT seed FROM content.campaign")}</code>", shown.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"repartir\"", shown.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"repartir\"", confirming.Page, StringComparison.Ordinal);
        Assert.Contains("Ninguém que ainda anota pode receber estes itens.", confirming.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task EveryLookupOfALabelIsRecorded()
    {
        await using var world = await OpenAsync("0");
        var (first, second) = (await LabelAsync(world, First), await LabelAsync(world, Second));
        var campaign = await CampaignAsync(world);

        _ = await world.GetAsync(ScreenPaths.CampaignCodeOf(first));
        var before = await world.ScalarAsync(Lookups);
        var one = await world.PostAsync(ScreenPaths.CampaignCodeOf(first), Asked(campaign));
        var other = await world.PostAsync(ScreenPaths.CampaignCodeOf(second), Asked(campaign));
        var again = await world.PostAsync(ScreenPaths.CampaignCodeOf(first), Asked(campaign, seen: "1"));
        var unknown = await world.PostAsync(ScreenPaths.CampaignCodeOf("AAA-AAA"), Asked(campaign));
        var missing = await world.GetAsync(Missing);

        Assert.Equal(string.Empty, before);
        AssertFact("Pessoa", First, one.Page);
        AssertFact("Pessoa", Second, other.Page);
        AssertFact("Pessoa", First, again.Page);
        Assert.Equal((HttpStatusCode.NotFound, missing.Status), (unknown.Status, (await world.GetAsync(ScreenPaths.CampaignCodeOf("AAA-AAA"))).Status));
        Assert.Equal(string.Join(',', new[] { first, second, first }.Select(label => $"{world.Curator}|{campaign}|{label}|t")), await world.ScalarAsync(Lookups));
    }

    [DatabaseFact]
    public async Task PageOfANameLoadedAgainRecordsNoOtherLookupAndOffersTheButton()
    {
        await using var world = await OpenAsync("0");
        var label = await LabelAsync(world, First);
        var asking = await world.GetAsync(ScreenPaths.CampaignCodeOf(label));
        var typed = Asked(await CampaignAsync(world), HiddenOf(CodeScreen.SeenField, asking.Page));

        var named = await world.PostAsync(ScreenPaths.CampaignCodeOf(label), typed);
        var once = await world.ScalarAsync(Lookups);
        var loaded = await world.PostAsync(ScreenPaths.CampaignCodeOf(label), typed);
        var twice = await world.ScalarAsync(Lookups);
        var anew = await world.PostAsync(ScreenPaths.CampaignCodeOf(label), Asked(await CampaignAsync(world), HiddenOf(CodeScreen.SeenField, loaded.Page)));

        AssertFact("Pessoa", First, named.Page);
        Assert.Equal((HttpStatusCode.Conflict, once), (loaded.Status, twice));
        Assert.Contains(CodeScreen.RepeatedNote, loaded.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(First, loaded.Page, StringComparison.Ordinal);
        AssertFact("Pessoa", First, anew.Page);
    }

    [DatabaseFact]
    public async Task OnlyCurationReachesTheAssignment()
    {
        await using var world = await OpenAsync("0");
        await LeaveAsync(world);
        var label = await LabelAsync(world, First);
        string[] read = [ScreenPaths.CampaignAssignment, ScreenPaths.CampaignRedistribution, ScreenPaths.CampaignCodeOf(label)];
        var redistributing = await ConfirmationAsync(world);

        var missing = await world.GetAsync(Missing, ReversalScreensWorld.Annotator);
        foreach (var route in read)
        {
            Assert.Equal(missing.Status, (await world.GetAsync(route, ReversalScreensWorld.Annotator)).Status);
        }

        foreach (var route in read[1..])
        {
            Assert.Equal(missing.Status, (await world.PostAsync(route, redistributing, ReversalScreensWorld.Annotator)).Status);
        }

        Assert.Equal(HttpStatusCode.NotFound, missing.Status);
        Assert.Equal((string.Empty, "0"), (await world.ScalarAsync(Lookups), await world.ScalarAsync(Draws)));

        // Who curates another domain works in it, and finds neither the campaign nor the code of this one.
        Assert.Equal(HttpStatusCode.SeeOther, (await world.GetAsync(ScreenPaths.CampaignAssignment, world.Other)).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await world.PostAsync(ScreenPaths.CampaignCodeOf(label), [redistributing[0]], world.Other)).Status);
        Assert.Equal(string.Empty, await world.ScalarAsync(Lookups));
    }

    [DatabaseFact]
    public async Task WhatSomebodyLeftIsDrawnAgainOnceAfterTheConfirmation()
    {
        await using var world = await OpenAsync("0");
        await LeaveAsync(world);
        var (label, had) = (await LabelAsync(world, Second), await world.ScalarAsync(InForce));

        var shown = await world.GetAsync(ScreenPaths.CampaignAssignment);
        var confirming = await world.GetAsync(ScreenPaths.CampaignRedistribution);
        var before = await world.ScalarAsync(Draws);
        var left = 3 - int.Parse(had, CultureInfo.InvariantCulture);
        var typed = await ConfirmationAsync(world);
        var changed = await world.PostAsync(ScreenPaths.CampaignRedistribution, [typed[0], new(RedistributionScreen.DivisionField, $"9{typed[1].Value}"), typed[2]]);
        var refused = await world.ScalarAsync(Draws);
        var drawn = await world.PostAsync(ScreenPaths.CampaignRedistribution, typed);
        var again = await world.PostAsync(ScreenPaths.CampaignRedistribution, typed);
        var after = await world.GetAsync(ScreenPaths.CampaignAssignment);

        Assert.Contains($"href=\"{ScreenPaths.CampaignRedistribution}\"", shown.Page, StringComparison.Ordinal);
        AssertFact($"Para {label}", left == 1 ? "1 item" : $"{left} itens", confirming.Page);
        Assert.Equal($"{left}:{label}={left}", typed[1].Value);
        Assert.Contains("o que falta mudou", changed.Page, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.OK, "0", "0"), (changed.Status, before, refused));
        Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.CampaignAssignment), (drawn.Status, drawn.Location));
        Assert.Equal(HttpStatusCode.OK, again.Status);
        Assert.Contains(AssignmentScreen.AlreadyDrawnNote, again.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(AssignmentScreen.AlreadyDrawnNote, after.Page, StringComparison.Ordinal);
        Assert.Equal(("1", "3"), (await world.ScalarAsync(Draws), await world.ScalarAsync(InForce)));
        Assert.NotEqual("3", had);
        Assert.Contains("Semente da repartição 1", after.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("deixou", after.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task OfTwoConfirmationsAtOnceTheOneThatLosesIsToldTheDivisionWasMade()
    {
        await using var world = await OpenAsync("0");
        await LeaveAsync(world);
        var typed = await ConfirmationAsync(world);

        var answers = await Task.WhenAll(world.PostAsync(ScreenPaths.CampaignRedistribution, typed), world.PostAsync(ScreenPaths.CampaignRedistribution, typed));

        var drawn = Assert.Single(answers, answer => answer.Status == HttpStatusCode.SeeOther);
        var lost = Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(ScreenPaths.CampaignAssignment, drawn.Location);
        Assert.Contains(AssignmentScreen.AlreadyDrawnNote, lost.Page, StringComparison.Ordinal);
        Assert.Equal(("1", "3"), (await world.ScalarAsync(Draws), await world.ScalarAsync(InForce)));
    }

    [DatabaseFact]
    public async Task CodeIsOfTheCampaignOfThePageEvenWithAnotherOpenedMeanwhile()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Campaign, typed)).Status);
        var (label, campaign) = (await LabelAsync(world, First), await CampaignAsync(world));
        var asking = await world.GetAsync(ScreenPaths.CampaignCodeOf(label));

        await SeededCampaigns.CloseAsync(world.Submissions.Database.AppConnectionString, SubmissionWorld.Domain);
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Campaign, typed)).Status);
        var found = await world.PostAsync(ScreenPaths.CampaignCodeOf(label), Asked(campaign));
        var unsaid = await world.PostAsync(ScreenPaths.CampaignCodeOf(label), []);

        Assert.NotEqual(campaign, await CampaignAsync(world));
        Assert.Contains($"name=\"{RedistributionScreen.CampaignField}\" value=\"{campaign}\"", asking.Page, StringComparison.Ordinal);
        AssertFact("Pessoa", First, found.Page);
        Assert.Equal(HttpStatusCode.NotFound, unsaid.Status);
        Assert.Equal($"{world.Curator}|{campaign}|{label}|t", await world.ScalarAsync(Lookups));
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheLookupGivesNoName()
    {
        await using var world = await OpenAsync("0");
        await LeaveAsync(world);
        await world.RefuseInTheChainAsync("campaign_label_read");

        var asked = await world.PostAsync(ScreenPaths.CampaignCodeOf(await LabelAsync(world, First)), Asked(await CampaignAsync(world)));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, asked.Status);
        Assert.Contains("a consulta não pôde ser registrada", asked.Page, StringComparison.Ordinal);
        Assert.DoesNotContain(First, asked.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ChainThatRefusesTheDrawKeepsTheItemsAsTheyWereAndSaysSo()
    {
        await using var world = await OpenAsync("0");
        await LeaveAsync(world);
        var had = await world.ScalarAsync(InForce);
        await world.RefuseInTheChainAsync("campaign_redistributed");

        var drawn = await world.PostAsync(ScreenPaths.CampaignRedistribution, await ConfirmationAsync(world));

        Assert.Equal((HttpStatusCode.ServiceUnavailable, had), (drawn.Status, await world.ScalarAsync(InForce)));
        Assert.Contains("nada foi repartido", drawn.Page, StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task DomainWithoutACampaignLeadsToTheScreenThatDeclaresOne()
    {
        await using var world = await ReversalScreensWorld.StartAsync();

        foreach (var route in new[] { ScreenPaths.CampaignAssignment, ScreenPaths.CampaignRedistribution, ScreenPaths.CampaignCodeOf("AAA-AAA") })
        {
            var answered = await world.GetAsync(route);
            Assert.Equal((HttpStatusCode.SeeOther, ScreenPaths.Campaign), (answered.Status, answered.Location));
        }
    }

    // Three comments between two people, drawn with the percentage of pairs given.
    private static async Task<ReversalScreensWorld> OpenAsync(string pairs)
    {
        var world = await ReversalScreensWorld.StartAsync();
        var typed = await CampaignReady.OfAsync(world);
        typed.RemoveAll(field => field.Key == CampaignTyped.PairField);
        typed.Add(new(CampaignTyped.PairField, pairs));
        Assert.Equal(HttpStatusCode.SeeOther, (await world.PostAsync(ScreenPaths.Campaign, typed)).Status);
        return world;
    }

    // Whoever was drawn fewer or as many: the first person, who leaves, always has at least one of three.
    private static Task LeaveAsync(ReversalScreensWorld world) =>
        SeededGrants.RevokeAsync(world.Submissions.Database, ReversalScreensWorld.Annotator, SubmissionWorld.NameOf(SubmissionWorld.Domain));

    // The fields as the page of the confirmation gives them, the division it shows among them.
    private static async Task<List<KeyValuePair<string, string>>> ConfirmationAsync(ReversalScreensWorld world)
    {
        var page = (await world.GetAsync(ScreenPaths.CampaignRedistribution)).Page;
        return
        [
            new(RedistributionScreen.CampaignField, await CampaignAsync(world)),
            new(RedistributionScreen.DivisionField, HiddenOf(RedistributionScreen.DivisionField, page)),
            new(RedistributionScreen.DrawsField, HiddenOf(RedistributionScreen.DrawsField, page)),
        ];
    }

    private static string HiddenOf(string field, string page) =>
        System.Text.RegularExpressions.Regex.Match(page, $"name=\"{field}\" value=\"([^\"]*)\"", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)).Groups[1].Value;

    // The fields the page of a code sends: the campaign it showed and how many times whoever asks had looked the code up.
    private static KeyValuePair<string, string>[] Asked(string campaign, string seen = "0") => [new(RedistributionScreen.CampaignField, campaign), new(CodeScreen.SeenField, seen)];

    private static Task<string> CampaignAsync(ReversalScreensWorld world) => world.ScalarAsync("SELECT max(id)::text FROM content.campaign");

    private static Task<string> LabelAsync(ReversalScreensWorld world, string name) =>
        world.ScalarAsync($"SELECT m.label FROM content.campaign_person m JOIN public.person p ON p.id = m.person_id WHERE p.name = '{name}'");

    private static void AssertRow(string label, string[] cells, string page) =>
        Assert.Matches($">{label}</th>\\s*{string.Join("\\s*", cells.Select(cell => $"<td[^>]*>(<span[^>]*>)*[^<]*(</span>)?{cell}(</span>)?</td>"))}", page);

    private static void AssertFact(string term, string said, string page) =>
        Assert.Matches($"<dt>{term}</dt>\\s*<dd>{System.Text.RegularExpressions.Regex.Escape(said)}</dd>", page);
}
