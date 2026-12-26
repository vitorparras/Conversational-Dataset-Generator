using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Agreement;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>
/// What a person who left an open campaign had not annotated is drawn again among the others, by a seed of its own: what was annotated and what each person has stays, nobody gets an item they
/// have or read, and what nobody can receive is counted.
/// </summary>
[Trait("Category", "Database")]
public sealed class RedistributionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RedistributionDrawsWithItsOwnSeed()
    {
        await using var left = await RedistributionCase.CreateAsync();
        var campaign = await left.OpenAsync(50);
        var seed = await left.SeedAsync(campaign);
        var abandoned = await left.GivenAsync(left.First, seed);
        var others = left.People.Skip(1).ToList();
        var codes = new Dictionary<long, string>();
        var have = new Dictionary<long, IReadOnlyList<long>>();
        foreach (var person in others)
        {
            codes[person] = await left.LabelAsync(campaign, person);
            have[person] = await left.GivenAsync(person, seed);
        }

        var names = await CampaignCase.ItemCodesAsync(left.Ready.World);
        await LeaveAsync(left);
        var before = await left.BoardAsync();
        var result = await left.RedistributeAsync(campaign);

        var own = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}/redistribution/1")));
        var readers = abandoned.ToDictionary(item => item, IReadOnlySet<long> (item) => others.Where(person => have[person].Contains(item)).ToHashSet());
        var redone = CampaignDraw.Of(new DrawSeed(own, names), codes, readers, 0);
        var after = await left.BoardAsync();
        Assert.Equal((CampaignOutcome.Done, abandoned.Count, 0, 0), (result.Outcome, before.Left, before.Unplaced, after.Left));
        Assert.Equal([seed, own], after.Draws.Select(draw => draw.Seed));
        foreach (var person in others)
        {
            Assert.Equal(redone[person], await left.GivenAsync(person, own));
            Assert.Equal([.. have[person], .. redone[person]], await left.GivenAsync(person, string.Empty, under: false));
        }

        var received = others.Where(person => redone[person].Count > 0).ToList();
        Assert.Equal(received.Select(person => KeyValuePair.Create(codes[person], redone[person].Count)).OrderBy(share => share.Key, StringComparer.Ordinal), before.Receives);
        Assert.Equal([$"campaign|{campaign}|campaign_redistributed|administrative_act|-|{left.Ready.World.Curator}"], await left.EventsAsync("campaign_redistributed"));
        Assert.Equal(
            received.Select(person => $"campaign|{campaign}|assignment_made|administrative_act|pessoa/{person}|{left.Ready.World.Curator}").Order(StringComparer.Ordinal),
            (await left.EventsAsync("assignment_made")).Skip(left.People.Count).Order(StringComparer.Ordinal));
    }

    [DatabaseFact]
    public async Task OnlyWhoReceivesAnItemHasAnAssignmentWrittenInTheChain()
    {
        await using var left = await RedistributionCase.CreateAsync(moreItems: 1);
        var campaign = await left.OpenAsync(0);
        await LeaveAsync(left);
        Assert.Equal(CampaignOutcome.Done, (await left.RedistributeAsync(campaign)).Outcome);

        // One item each: the one left goes to one of the two who stayed, and the other gets nothing.
        var received = await left.ReadAsync($"SELECT string_agg(person_id::text, ',') FROM content.assignment WHERE seed <> '{await left.SeedAsync(campaign)}'");
        Assert.Equal(
            [$"campaign|{campaign}|assignment_made|administrative_act|pessoa/{received}|{left.Ready.World.Curator}"],
            (await left.EventsAsync("assignment_made")).Skip(left.People.Count));
    }

    [DatabaseFact]
    public async Task RedistributionKeepsWhatWasDecided()
    {
        await using var left = await RedistributionCase.CreateAsync();
        var campaign = await left.OpenAsync(50);
        var seed = await left.SeedAsync(campaign);
        var had = await left.GivenAsync(left.First, seed);
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(left.Ready.World, had[0], left.First));
        const string Annotated = "SELECT string_agg(to_jsonb(n)::text, ',' ORDER BY n.id) FROM content.annotation n";
        var written = await left.ReadAsync(Annotated);

        // The grant ended and the daily round has not removed anything yet: the items are left all the same.
        await SeededGrants.RevokeAsync(left.Ready.World.Content.Database, left.First, "zqx-domain-a");
        var label = await left.LabelAsync(campaign, left.First);
        var before = (await left.BoardAsync()).Shares.Single(share => share.Label == label);
        Assert.Equal(CampaignOutcome.Done, (await left.RedistributeAsync(campaign)).Outcome);

        var after = (await left.BoardAsync()).Shares.Single(share => share.Label == label);
        Assert.Equal((false, had.Count, 1, had.Count - 1), (before.Annotates, before.Items, before.Decided, before.Left));
        Assert.Equal((false, 1, 1, 0), (after.Annotates, after.Items, after.Decided, after.Left));
        Assert.Equal(written, await left.ReadAsync(Annotated));
        Assert.Equal(
            had.Skip(1).Order(),
            (await left.GivenAsync(left.People[1], seed, under: false)).Concat(await left.GivenAsync(left.People[2], seed, under: false)).Order());
    }

    [DatabaseFact]
    public async Task NobodyGetsTheSameItemTwiceByRedistribution()
    {
        await using var left = await RedistributionCase.CreateAsync();
        var third = left.People[2];
        var before = await left.OpenAsync(100);
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(left.Ready.World, left.Items[0], third));
        Assert.Equal(CampaignOutcome.Done, await left.Ready.CloseAsync(before));
        var campaign = await left.OpenAsync(100);

        // The two who had not read the first item have it, so that the only one who could take it from the first person has read it.
        await LeaveAsync(left);
        var board = await left.BoardAsync();
        Assert.Equal(CampaignOutcome.Done, (await left.RedistributeAsync(campaign)).Outcome);

        var after = await left.BoardAsync();
        Assert.Equal((1, 1, 1), (board.Unplaced, after.Left, after.Unplaced));
        Assert.Equal(
            "1",
            await left.ReadAsync($"SELECT max(n)::text FROM (SELECT count(*) AS n FROM content.assignment WHERE campaign_id = {campaign} GROUP BY person_id, item_id) g"));
        Assert.DoesNotContain(left.Items[0], await left.GivenAsync(third, await left.SeedAsync(before), under: false));
    }

    [DatabaseFact]
    public async Task PairLeftByBothGoesToTwoOthers()
    {
        await using var left = await RedistributionCase.CreateAsync(morePeople: 2, moreItems: 4);
        var campaign = await left.OpenAsync(100);
        var seed = await left.SeedAsync(campaign);
        var both = (await left.GivenAsync(left.First, seed)).Intersect(await left.GivenAsync(left.People[1], seed)).ToList();

        await LeaveAsync(left);
        await SeededGrants.RevokeAsync(left.Ready.World.Content.Database, left.People[1], "zqx-domain-a");
        Assert.Equal(CampaignOutcome.Done, (await left.RedistributeAsync(campaign)).Outcome);

        var after = await left.BoardAsync();
        Assert.NotEmpty(both);
        Assert.Equal((0, 0), (after.Left, after.Unplaced));
        Assert.Empty(both.Except(await left.GivenAsync(left.People[2], string.Empty, under: false)));
        Assert.Empty(both.Except(await left.GivenAsync(left.People[3], string.Empty, under: false)));
    }

    [DatabaseFact]
    public async Task WhoComesBackLeftTheItemsAllTheSameAndCanReceiveThem()
    {
        await using var left = await RedistributionCase.CreateAsync(morePeople: 0, moreItems: 0);
        var campaign = await left.OpenAsync(100);
        await LeaveAsync(left);
        await SeededGrants.GrantAsync(left.Ready.World.Content.Database, left.First, "zqx-domain-a", "Anotação");
        var label = await left.LabelAsync(campaign, left.First);

        var back = (await left.BoardAsync()).Shares.Single(share => share.Label == label);
        Assert.Equal(CampaignOutcome.Done, (await left.RedistributeAsync(campaign)).Outcome);

        var after = (await left.BoardAsync()).Shares.Single(share => share.Label == label);
        Assert.Equal((true, 2, 2), (back.Annotates, back.Items, back.Left));
        Assert.Equal((true, 2, 0), (after.Annotates, after.Items, after.Left));
    }

    [DatabaseFact]
    public async Task WhoComesBackBeforeTheDailyRoundHoldsNothingThatWasDrawnToAnother()
    {
        await using var left = await RedistributionCase.CreateAsync();
        var campaign = await left.OpenAsync(0);
        var had = await left.GivenAsync(left.First, await left.SeedAsync(campaign));
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(left.Ready.World, had[0], left.First));
        var label = await left.LabelAsync(campaign, left.First);

        var ended = await left.ExpireAsync(left.First);
        Assert.Equal(CampaignOutcome.Done, (await left.RedistributeAsync(campaign)).Outcome);
        await SeededGrants.GrantAsync(left.Ready.World.Content.Database, left.First, "zqx-domain-a", "Anotação");

        var back = (await left.BoardAsync()).Shares.Single(share => share.Label == label);
        Assert.Equal((true, 1, 1, 0), (back.Annotates, back.Items, back.Decided, back.Left));
        Assert.Equal(
            "0",
            await left.ReadAsync("SELECT count(*)::text FROM (SELECT a.item_id FROM content.assignment a WHERE a.removed_at IS NULL GROUP BY a.item_id HAVING count(*) > 1) d"));
        Assert.Equal([$"domain_grant|{ended}|assignment_removed|administrative_act|pessoa/{left.First}"], await left.EventsAsync("assignment_removed"));
    }

    [DatabaseFact]
    public async Task WhoIsGrantedAgainBeforeTheDailyRoundKeepsWhatWasNotDrawnAgain()
    {
        await using var left = await RedistributionCase.CreateAsync();
        var campaign = await left.OpenAsync(0);
        var had = await left.GivenAsync(left.First, await left.SeedAsync(campaign));
        _ = await left.ExpireAsync(left.First);

        var granted = await new DomainGrantRegistry(left.Ready.World.Content.DataSource).GrantAsync(
            left.Ready.World.Curator,
            "zqx-active",
            "zqx-domain-a",
            new DomainGrantTerms(DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)), "zqx-finalidade: os testes", "zqx-termo/1", "Anotação"),
            Token);

        Assert.Equal(DomainGrantOutcome.Granted, granted);
        Assert.NotEmpty(had);
        Assert.Equal(
            string.Join(',', had),
            await left.ReadAsync($"SELECT string_agg(item_id::text, ',' ORDER BY position) FROM content.assignment WHERE person_id = {left.First} AND removed_at IS NULL"));
        Assert.Empty(await left.EventsAsync("assignment_removed"));
    }

    [DatabaseFact]
    public async Task WithNobodyElseToReceiveNothingIsWritten()
    {
        await using var left = await RedistributionCase.CreateAsync(morePeople: 0, moreItems: 0);
        var campaign = await left.OpenAsync(100);

        await LeaveAsync(left);
        var board = await left.BoardAsync();
        var result = await left.RedistributeAsync(campaign);

        Assert.Equal((2, 2, 0, CampaignOutcome.Changed), (board.Left, board.Unplaced, board.Receives.Count, result.Outcome));
        Assert.Empty(await left.EventsAsync("campaign_redistributed"));
        Assert.Single((await left.BoardAsync()).Draws);
    }

    [DatabaseFact]
    public async Task OnlyWhatTheCurationSawInTheCampaignOpenIsDrawnAgain()
    {
        await using var left = await RedistributionCase.CreateAsync();
        var campaign = await left.OpenAsync(50);
        await LeaveAsync(left);
        var seen = (await left.BoardAsync()).Division;
        var by = left.Ready.Curator;

        var refused = new[]
        {
            (await left.Assignments.RedistributeAsync(by, campaign, $"9{seen}", Token)).Outcome,
            (await left.Assignments.RedistributeAsync(by, campaign + 1, seen, Token)).Outcome,
            (await left.Assignments.RedistributeAsync(by with { PersonId = left.People[1] }, campaign, seen, Token)).Outcome,
        };
        var drawn = await left.Assignments.RedistributeAsync(by, campaign, seen, Token);
        var again = await left.Assignments.RedistributeAsync(by, campaign, seen, Token);
        Assert.Equal(CampaignOutcome.Done, await left.Ready.CloseAsync(campaign));
        var closed = await left.Assignments.RedistributeAsync(by, campaign, seen, Token);

        Assert.Equal([CampaignOutcome.Changed, CampaignOutcome.NotOpen, CampaignOutcome.NotCuration], refused);
        Assert.Equal((CampaignOutcome.Done, CampaignOutcome.Changed, CampaignOutcome.NotOpen), (drawn.Outcome, again.Outcome, closed.Outcome));
        Assert.Single(await left.EventsAsync("campaign_redistributed"));
    }

    [DatabaseFact]
    public async Task OfTwoRedistributionsAtOnceOnlyOneIsDrawn()
    {
        await using var left = await RedistributionCase.CreateAsync();
        var campaign = await left.OpenAsync(50);
        await LeaveAsync(left);
        var seen = (await left.BoardAsync()).Division;

        var drawn = await Task.WhenAll(
            left.Assignments.RedistributeAsync(left.Ready.Curator, campaign, seen, Token), left.Assignments.RedistributeAsync(left.Ready.Curator, campaign, seen, Token));

        Assert.Equal([CampaignOutcome.Done, CampaignOutcome.Changed], drawn.Select(result => result.Outcome).Order());
        Assert.Equal(2, (await left.BoardAsync()).Draws.Count);
        Assert.Single(await left.EventsAsync("campaign_redistributed"));
    }

    [DatabaseFact]
    public async Task AnotherDivisionOfTheSameTotalIsNotDrawn()
    {
        await using var left = await RedistributionCase.CreateAsync();
        var campaign = await left.OpenAsync(100);
        await LeaveAsync(left);
        var seen = await left.BoardAsync();

        // Who comes back still left the items, and now receives some of them: the total is the one of before.
        await SeededGrants.GrantAsync(left.Ready.World.Content.Database, left.First, "zqx-domain-a", "Anotação");
        var now = await left.BoardAsync();
        var refused = await left.Assignments.RedistributeAsync(left.Ready.Curator, campaign, seen.Division, Token);
        var untouched = await left.EventsAsync("campaign_redistributed");
        var drawn = await left.Assignments.RedistributeAsync(left.Ready.Curator, campaign, now.Division, Token);

        Assert.Equal(seen.Left, now.Left);
        Assert.NotEqual(seen.Receives, now.Receives);
        Assert.Equal((CampaignOutcome.Changed, CampaignOutcome.Done), (refused.Outcome, drawn.Outcome));
        Assert.Empty(untouched);
    }

    [DatabaseFact]
    public async Task WhatAPairLacksIsLeftByTheLastToLeaveAndNotByWhoWasGivenItLast()
    {
        await using var left = await RedistributionCase.CreateAsync(morePeople: 2);
        var (campaign, stayed) = await FirstOfAPairReplacedAsync(left);

        await LeaveAsync(left, stayed);

        Assert.Equal([await left.LabelAsync(campaign, stayed)], (await left.BoardAsync()).Shares.Where(share => share.Left > 0).Select(share => share.Label));
    }

    [DatabaseFact]
    public async Task WhatAPairLacksIsLeftByWhoTheDailyRoundHasYetToRemove()
    {
        await using var left = await RedistributionCase.CreateAsync(morePeople: 2);
        var (campaign, stayed) = await FirstOfAPairReplacedAsync(left);

        _ = await left.ExpireAsync(stayed);

        Assert.Equal([await left.LabelAsync(campaign, stayed)], (await left.BoardAsync()).Shares.Where(share => share.Left > 0).Select(share => share.Label));
    }

    /// <summary>Opens the campaign with every item read by two, and of the two of one item replaces the one who was given it last; answers the campaign and the one who stayed.</summary>
    private static async Task<(long Campaign, long Stayed)> FirstOfAPairReplacedAsync(RedistributionCase left)
    {
        var campaign = await left.OpenAsync(100);
        var pair = (await left.ReadAsync($"SELECT string_agg(person_id::text, ',' ORDER BY id DESC) FROM content.assignment WHERE item_id = {left.Items[0]}")).Split(',');
        await LeaveAsync(left, long.Parse(pair[0], CultureInfo.InvariantCulture));
        Assert.Equal(CampaignOutcome.Done, (await left.RedistributeAsync(campaign)).Outcome);
        return (campaign, long.Parse(pair[1], CultureInfo.InvariantCulture));
    }

    private static Task LeaveAsync(RedistributionCase left) => LeaveAsync(left, left.First);

    private static async Task LeaveAsync(RedistributionCase left, long person)
    {
        var name = Assert.Single(await left.Ready.World.Content.Database.FirstColumnAsOwnerAsync($"SELECT name FROM public.person WHERE id = {person}"));
        Assert.Equal(DomainGrantOutcome.Revoked, await new DomainGrantRegistry(left.Ready.World.Content.DataSource).RevokeAsync(name, "zqx-domain-a", Token));
    }
}
