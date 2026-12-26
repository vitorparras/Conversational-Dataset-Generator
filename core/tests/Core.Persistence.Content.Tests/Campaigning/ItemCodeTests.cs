using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Agreement;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>
/// Every item goes by a code drawn when it is written, which never changes and says nothing of it, and every draw of a campaign is redone from the seed and these codes; a campaign opened
/// before the items had one is still redone from their numbers.
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemCodeTests
{
    // Enough of them for two orders never to be the same by chance.
    private const int Many = 22;

    private const string Returning =
        "SELECT coalesce(string_agg(item_id::text, ',' ORDER BY position), '') FROM content.assignment WHERE person_id = @person AND passage = 2";

    private const string AsBeforeTheCode =
        "ALTER TABLE content.campaign DISABLE TRIGGER USER; UPDATE content.campaign SET drawn_by = 'number'; ALTER TABLE content.campaign ENABLE TRIGGER USER";

    [DatabaseFact]
    public async Task EveryItemIsBornWithACode()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("comment", 5, covered: false);

        var codes = await CampaignCase.ItemCodesAsync(world);
        var listed = await world.Content.OwnerInDomainAsync(1, "SELECT count(*) FROM content.item_listing l JOIN content.item_text t ON t.id = l.item_id AND t.code = l.code");
        var repeated = await Assert.ThrowsAsync<PostgresException>(() => world.Content.AsSuperuserInDomainAsync(
            1,
            "ALTER TABLE content.item_text DISABLE TRIGGER USER; INSERT INTO content.item_text OVERRIDING SYSTEM VALUE "
            + "SELECT (jsonb_populate_record(t, jsonb_build_object('id', t.id + 1000))).* FROM content.item_text t WHERE t.id = @item",
            ("item", items[0])));

        Assert.Equal(items.Order(), codes.Keys.Order());
        Assert.All(codes.Values, code => Assert.Matches("^[A-HJ-NP-Z2-9]{16}$", code));
        Assert.Equal((long)items.Count, listed);
        Assert.Equal("item_text_code_is_of_one_item", repeated.ConstraintName);
    }

    [DatabaseFact]
    public async Task CodeNeverChanges()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        _ = await world.MaterialAsync("comment", 2, covered: false);
        var before = await CampaignCase.ItemCodesAsync(world);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Content.AsSuperuserAsync("UPDATE content.item_text SET code = public.draw_item_code()"));
        var listed = await world.RefusalAsync(ContentActor.Person(world.Curator), "UPDATE content.item_listing SET code = public.draw_item_code()");
        var inTheList = await Assert.ThrowsAsync<PostgresException>(() => world.Content.AsSuperuserAsync(
            "SET session_replication_role = replica; UPDATE content.item_listing SET code = public.draw_item_code()"));

        Assert.Equal(("CE006", $"{PostgresErrorCodes.InsufficientPrivilege}:", "CE006", "item_listing"), (refused.SqlState, listed, inTheList.SqlState, inTheList.TableName));
        Assert.Equal(before, await CampaignCase.ItemCodesAsync(world));
    }

    [DatabaseFact]
    public async Task CodeSaysNothingOfTheOrder()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        await using var another = await AssignmentWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("comment", Many, covered: false);
        var (_, others) = await another.MaterialAsync("comment", Many, covered: false);

        var codes = await CampaignCase.ItemCodesAsync(world);
        var elsewhere = await CampaignCase.ItemCodesAsync(another);

        // Neither the order they came in, nor a beginning the items of a batch share, nor anything told from the number: the same numbers have other codes in another installation.
        Assert.NotEqual(items.Order(), items.OrderBy(item => codes[item], StringComparer.Ordinal));
        Assert.Equal(Many, codes.Values.Select(code => code[..8]).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(items, others);
        Assert.Empty(codes.Values.Intersect(elsewhere.Values, StringComparer.Ordinal));
    }

    [DatabaseFact]
    public async Task WhatComesBackToThePersonIsRedoneFromTheCodes()
    {
        await using var left = await RedistributionCase.CreateAsync(morePeople: 0, moreItems: Many);
        Assert.Equal(CampaignOutcome.Done, (await left.Ready.OpenAsync(left.Ready.Declared with { RepeatPercent = 50 })).Outcome);
        var campaign = (await left.Ready.LatestAsync()).Id;
        var seed = new DrawSeed(await left.SeedAsync(campaign), await CampaignCase.ItemCodesAsync(left.Ready.World));

        var returning = Assert.IsType<string>(
            await left.Ready.World.Content.InDomainAsync(ContentActor.Person(left.Ready.World.Curator), 1, Returning, ("person", left.First)));

        var drawn = left.Items.Select(item => new DrawnItem(item, ReadBefore: false, Replicated: false)).ToList();
        Assert.Equal(string.Join(',', CampaignDraw.Returning(seed, await left.LabelAsync(campaign, left.First), drawn, 50)), returning);
        Assert.Equal((Many + 2) / 2, returning.Split(',').Length);
    }

    [DatabaseFact]
    public async Task RedistributionUsesTheCode()
    {
        await using var left = await RedistributionCase.CreateAsync(moreItems: Many);
        var campaign = await left.OpenAsync(50);

        await AssertDrawnAgainByAsync(left, campaign, await CampaignCase.ItemCodesAsync(left.Ready.World));

        Assert.True((await left.BoardAsync()).ByCode);
    }

    [DatabaseFact]
    public async Task OldCampaignIsStillRedone()
    {
        await using var left = await RedistributionCase.CreateAsync(moreItems: Many);
        var campaign = await left.OpenAsync(50);
        _ = await left.Ready.World.Content.AsSuperuserAsync(AsBeforeTheCode);

        await AssertDrawnAgainByAsync(left, campaign, left.Items.ToDictionary(item => item, item => item.ToString(CultureInfo.InvariantCulture)));

        Assert.False((await left.BoardAsync()).ByCode);
    }

    /// <summary>Has the first person leave, draws again what they left, and redoes that draw from the seed and the names given.</summary>
    private static async Task AssertDrawnAgainByAsync(RedistributionCase left, long campaign, IReadOnlyDictionary<long, string> names)
    {
        var seed = await left.SeedAsync(campaign);
        var abandoned = await left.GivenAsync(left.First, seed);
        var (codes, readers) = (new Dictionary<long, string>(), abandoned.ToDictionary(item => item, _ => new HashSet<long>()));
        foreach (var person in left.People.Skip(1))
        {
            codes[person] = await left.LabelAsync(campaign, person);
            foreach (var item in (await left.GivenAsync(person, seed)).Intersect(abandoned))
            {
                _ = readers[item].Add(person);
            }
        }

        await SeededGrants.RevokeAsync(left.Ready.World.Content.Database, left.First, "zqx-domain-a");
        Assert.Equal(CampaignOutcome.Done, (await left.RedistributeAsync(campaign)).Outcome);

        var own = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}/redistribution/1")));
        var redone = CampaignDraw.Of(new DrawSeed(own, names), codes, readers.ToDictionary(item => item.Key, IReadOnlySet<long> (item) => item.Value), 0);
        foreach (var person in codes.Keys)
        {
            Assert.Equal(redone[person], await left.GivenAsync(person, own));
        }
    }
}
