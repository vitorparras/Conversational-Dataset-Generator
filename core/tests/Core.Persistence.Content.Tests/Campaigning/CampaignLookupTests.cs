using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the curation reads of a campaign by code, the name behind one code only with its record in the chain, and nothing written when the chain refuses.</summary>
[Trait("Category", "Database")]
public sealed class CampaignLookupTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task BoardCountsWhatEachCodeHas()
    {
        await using var read = await RedistributionCase.CreateAsync();
        var campaign = await read.OpenAsync(50);
        var seed = await read.SeedAsync(campaign);
        var given = new List<IReadOnlyList<long>>();
        foreach (var person in read.People)
        {
            given.Add(await read.GivenAsync(person, seed));
        }

        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(read.Ready.World, given[0][0], read.First));
        var board = await read.BoardAsync();

        var pairs = given.SelectMany(items => items).GroupBy(item => item).Where(item => item.Count() == 2).Select(item => item.Key).ToHashSet();
        var expected = new List<(string, bool, int, int, int, int)>();
        foreach (var (person, items) in read.People.Zip(given))
        {
            expected.Add((await read.LabelAsync(campaign, person), true, items.Count, items.Count(pairs.Contains), person == read.First ? 1 : 0, 0));
        }

        Assert.Equal((campaign, 1, true, 8, 4, 0, 0), (board.Campaign, board.Number, board.Open, board.Items, board.Pairs, board.Left, board.Unplaced));
        Assert.Equal(expected.OrderBy(share => share.Item1, StringComparer.Ordinal), board.Shares.Select(share => (share.Label, share.Annotates, share.Items, share.Paired, share.Decided, share.Left)));
        Assert.Null(await read.Assignments.BoardAsync(2, Token));
    }

    [DatabaseFact]
    public async Task ItemEmptiedIsOutOfTheBoardAndOfWhatIsLeft()
    {
        await using var read = await RedistributionCase.CreateAsync(moreItems: 0);
        _ = await read.OpenAsync(100);
        var emptied = await read.Ready.World.Content.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(read.Ready.World.Curator), 1, read.Items[0], EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
        foreach (var person in read.People)
        {
            await SeededGrants.RevokeAsync(read.Ready.World.Content.Database, person, "zqx-domain-a");
        }

        var board = await read.BoardAsync();

        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
        Assert.Equal((1, 1, 2, 2, 2), (board.Items, board.Pairs, board.Shares.Sum(share => share.Items), board.Left, board.Unplaced));
    }

    [DatabaseFact]
    public async Task NameComesOnlyWithTheRecordOfWhoAsked()
    {
        await using var read = await RedistributionCase.CreateAsync();
        var campaign = await read.OpenAsync(50);
        var label = await read.LabelAsync(campaign, read.First);
        Assert.Equal(CampaignOutcome.Done, await read.Ready.CloseAsync(campaign));

        var found = await read.Assignments.LookUpAsync(read.Ready.Curator, new LabelAsked(campaign, label, Seen: 0), Token);
        var unknown = await read.Assignments.LookUpAsync(read.Ready.Curator, new LabelAsked(campaign, "AAA-AAA", Seen: 0), Token);
        var refused = await read.Assignments.LookUpAsync(read.Ready.Curator with { PersonId = read.First }, new LabelAsked(campaign, label, Seen: 0), Token);

        Assert.Equal((CampaignOutcome.Done, "zqx-active"), (found.Outcome, found.Name));
        Assert.Equal((CampaignOutcome.LabelUnknown, null), (unknown.Outcome, unknown.Name));
        Assert.Equal((CampaignOutcome.NotCuration, null), (refused.Outcome, refused.Name));
        Assert.Equal([$"campaign|{campaign}|campaign_label_read|administrative_act|pessoa/{read.First}|{read.Ready.World.Curator}"], await read.EventsAsync("campaign_label_read"));
    }

    [DatabaseFact]
    public async Task PageSentAgainRecordsNoOtherLookupAndGivesNoName()
    {
        await using var read = await RedistributionCase.CreateAsync();
        var campaign = await read.OpenAsync(50);
        var (first, second) = (await read.LabelAsync(campaign, read.First), await read.LabelAsync(campaign, read.People[1]));
        var asked = new LabelAsked(campaign, first, await read.Assignments.LookupsAsync(read.Ready.Curator, campaign, first, Token));

        var answers = await Task.WhenAll(read.Assignments.LookUpAsync(read.Ready.Curator, asked, Token), read.Assignments.LookUpAsync(read.Ready.Curator, asked, Token));
        var recorded = await read.EventsAsync("campaign_label_read");
        var seen = (await read.Assignments.LookupsAsync(read.Ready.Curator, campaign, first, Token), await read.Assignments.LookupsAsync(read.Ready.Curator, campaign, second, Token));
        var anew = await read.Assignments.LookUpAsync(read.Ready.Curator, asked with { Seen = 1 }, Token);

        Assert.Equal([(CampaignOutcome.Done, "zqx-active"), (CampaignOutcome.Changed, null)], answers.Select(answer => (answer.Outcome, answer.Name)).OrderBy(answer => answer.Outcome));
        Assert.Single(recorded);
        Assert.Equal((1, 0), seen);
        Assert.Equal((CampaignOutcome.Done, "zqx-active"), (anew.Outcome, anew.Name));
    }

    [DatabaseFact]
    public async Task EventOfTheLookupSaysTheCodeAndNotWhoseItIs()
    {
        await using var read = await RedistributionCase.CreateAsync();
        var campaign = await read.OpenAsync(50);
        var label = await read.LabelAsync(campaign, read.First);
        _ = await read.Assignments.LookUpAsync(read.Ready.Curator, new LabelAsked(campaign, label, Seen: 0), Token);

        var now = DateTimeOffset.UtcNow;
        var events = await new AccessSeries(read.Ready.World.Content.DataSource).PageAsync(new AccessFilter(now.AddDays(-1), now.AddDays(1)) { Take = 100 }, Token);

        var told = Assert.Single(events, line => line.Step == CustodyStep.CampaignLabelRead);
        Assert.Equal((label, new CustodyItem(CustodyItemKind.Campaign, campaign)), (told.Label, told.Item));
        Assert.DoesNotContain("zqx-active", told.ToString(), StringComparison.Ordinal);
        Assert.All(events.Where(line => line.Step != CustodyStep.CampaignLabelRead), line => Assert.Null(line.Label));
    }

    [DatabaseFact]
    public async Task BrokenChainGivesNoNameAndNoItem()
    {
        await using var read = await LeftAsync();
        var board = await read.BoardAsync();
        await read.Ready.World.Content.BreakTheChainAsync();

        var name = await read.Assignments.LookUpAsync(read.Ready.Curator, new LabelAsked(board.Campaign, board.Shares[0].Label, Seen: 0), Token);
        var drawn = await read.RedistributeAsync(board.Campaign);

        Assert.Equal((CampaignOutcome.NotRecorded, null), (name.Outcome, name.Name));
        Assert.Equal((CampaignOutcome.NotRecorded, CustodyOutcome.ChainBroken), (drawn.Outcome, drawn.Refusal?.Outcome));
        Assert.Single((await read.BoardAsync()).Draws);
    }

    [DatabaseTheory]
    [InlineData("40001", CustodyOutcome.Conflict)]
    [InlineData("CE002", CustodyOutcome.ChainBroken)]
    public async Task RedistributionTheChainRefusesAtTheCommitIsNotRecorded(string sqlState, CustodyOutcome refusal)
    {
        await using var read = await LeftAsync();
        _ = await read.Ready.World.Content.AsSuperuserAsync(RefusedAtTheCommit(sqlState));

        var drawn = await read.RedistributeAsync((await read.BoardAsync()).Campaign);

        Assert.Equal((CampaignOutcome.NotRecorded, refusal), (drawn.Outcome, drawn.Refusal?.Outcome));
        Assert.Single((await read.BoardAsync()).Draws);
    }

    [DatabaseFact]
    public async Task RedistributionTheDatabaseRefusesForAnotherReasonIsNotToldAsABrokenChain()
    {
        await using var read = await LeftAsync();
        var campaign = (await read.BoardAsync()).Campaign;
        _ = await read.Ready.World.Content.AsSuperuserAsync(RefusedAtTheCommit(PostgresErrorCodes.CheckViolation));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => read.RedistributeAsync(campaign));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Single((await read.BoardAsync()).Draws);
    }

    private static async Task<RedistributionCase> LeftAsync()
    {
        var read = await RedistributionCase.CreateAsync();
        _ = await read.OpenAsync(50);
        await SeededGrants.RevokeAsync(read.Ready.World.Content.Database, read.First, "zqx-domain-a");
        return read;
    }

    private static string RefusedAtTheCommit(string sqlState) =>
        "CREATE FUNCTION public.zqx_refuses() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $f$ "
        + $"BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = '{sqlState}'; END $f$; "
        + "CREATE CONSTRAINT TRIGGER zqx_refuses AFTER INSERT ON public.custody_event DEFERRABLE INITIALLY DEFERRED "
        + "FOR EACH ROW WHEN (NEW.step = 'campaign_redistributed') EXECUTE FUNCTION public.zqx_refuses()";
}
