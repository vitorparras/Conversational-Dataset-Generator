using System.Data;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What changes in the domain between the review of a declaration and its opening is named and opens nothing, whether the opening reads it or the database refuses it.</summary>
[Trait("Category", "Database")]
public sealed class CampaignOpeningRaceTests
{
    private const string HeldEvent =
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'person', 1, 'person_created', 'administrative_act')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WhoStopsAnnotatingWhileTheCampaignOpensIsNamed()
    {
        await using var ready = await CampaignCase.CreateAsync();
        Task<CampaignResult> opening;
        await using (var holding = await ContentTransaction.BeginAsync(ready.World.Content.DataSource, ready.World.Content.Actor, 1, IsolationLevel.Serializable, Token))
        {
            await using var held = holding.CreateCommand(HeldEvent);
            _ = await held.ExecuteNonQueryAsync(Token);
            opening = ready.OpenAsync(ready.Declared);
            await Contention.UntilSomeoneWaitsAsync(ready.World.Content, writing: opening);
            await SeededGrants.RevokeAsync(ready.World.Content.Database, ready.World.Second, "zqx-domain-a");
            await holding.CommitAsync(Token);
        }

        await AssertNamedAsync(ready, CampaignDefect.PersonNotAnnotating, await opening.WaitAsync(TimeSpan.FromSeconds(30), Token));
    }

    [DatabaseFact]
    public async Task ItemEmptiedAfterTheReviewIsNamed()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var shown = await ready.Campaigns.GroundAsync(ready.Curator, ready.Declared, CampaignCase.Setting, Token);
        var reviewed = ready.Declared with { Reviewed = new CampaignReviewed(SeededAnnotations.Version, shown.ItemsDigest) };
        var emptied = await ready.World.Content.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(ready.World.Curator), 1, ready.Comments[0], EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);

        var refused = await ready.OpenAsync(reviewed);

        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
        await AssertNamedAsync(ready, CampaignDefect.ItemsChanged, refused);
    }

    [DatabaseFact]
    public async Task ItemsShownInTheReviewAndUnchangedOpen()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var shown = await ready.Campaigns.GroundAsync(ready.Curator, ready.Declared, CampaignCase.Setting, Token);

        var opened = await ready.OpenAsync(ready.Declared with { Reviewed = new CampaignReviewed(SeededAnnotations.Version, shown.ItemsDigest) });

        Assert.Equal(CampaignOutcome.Done, opened.Outcome);
    }

    [DatabaseFact]
    public async Task VersionTheDatabaseDoesNotKeepIsNamed()
    {
        await using var ready = await CampaignCase.CreateAsync();

        var refused = await ready.Campaigns.OpenAsync(ready.Curator, ready.Declared, new CampaignSetting("zqx-outra-versao", Suggests: true), Token);

        await AssertNamedAsync(ready, CampaignDefect.TaxonomyChanged, refused);
    }

    [DatabaseTheory]
    [InlineData("campaign_open_once", CampaignDefect.AnotherOpen)]
    [InlineData("campaign_person_annotates", CampaignDefect.PersonNotAnnotating)]
    [InlineData("assignment_to_who_annotates", CampaignDefect.PersonNotAnnotating)]
    [InlineData("campaign_of_version", CampaignDefect.TaxonomyChanged)]
    [InlineData("campaign_item_of_item", CampaignDefect.ItemsChanged)]
    [InlineData("assignment_of_accepted_item", CampaignDefect.ItemsChanged)]
    public async Task GuardOfTheDatabaseThatRefusesTheOpeningSaysWhatChanged(string guard, CampaignDefect changed)
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.World.Content.AsSuperuserAsync(RefusedBy(guard));

        await AssertNamedAsync(ready, changed, await ready.OpenAsync(ready.Declared));
    }

    [DatabaseFact]
    public async Task CurationLostWhileTheCampaignOpensIsNotCuration()
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.World.Content.AsSuperuserAsync(RefusedBy("campaign_opened_by_the_curation"));

        Assert.Equal(CampaignOutcome.NotCuration, (await ready.OpenAsync(ready.Declared)).Outcome);
    }

    [DatabaseFact]
    public async Task GuardThatTellsOfNoChangeIsNotToldAsOne()
    {
        await using var ready = await CampaignCase.CreateAsync();
        _ = await ready.World.Content.AsSuperuserAsync(RefusedBy("zqx_guard"));

        var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => ready.OpenAsync(ready.Declared));

        Assert.Equal("zqx_guard", refused.ConstraintName);
    }

    private static async Task AssertNamedAsync(CampaignCase ready, CampaignDefect changed, CampaignResult refused)
    {
        Assert.Equal(CampaignOutcome.Defective, refused.Outcome);
        Assert.Equal([changed], refused.Defects);
        Assert.Equal(0L, await ready.World.Content.InDomainAsync(1, CampaignCase.Count));
        Assert.Empty(await ready.EventsAsync());
    }

    private static string RefusedBy(string guard) =>
        "CREATE FUNCTION public.zqx_refuses() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + $"BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = 'CE007', CONSTRAINT = '{guard}'; END $f$; "
        + "CREATE TRIGGER zqx_refuses AFTER INSERT ON content.campaign FOR EACH ROW EXECUTE FUNCTION public.zqx_refuses()";
}
