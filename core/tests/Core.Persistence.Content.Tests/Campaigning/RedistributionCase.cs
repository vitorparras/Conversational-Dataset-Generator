using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A campaign open over two comments and any more asked for, among the two people of the case and any more asked for, and the piece of production that shows and draws again what one leaves.</summary>
internal sealed class RedistributionCase : IAsyncDisposable
{
    private RedistributionCase(CampaignCase ready, IReadOnlyList<long> people, IReadOnlyList<long> items)
    {
        (Ready, People, Items) = (ready, people, items);
        Assignments = new CampaignAssignments(ready.World.Content.DataSource, TimeProvider.System, CampaignCase.Drawing);
    }

    internal CampaignCase Ready { get; }

    internal CampaignAssignments Assignments { get; }

    /// <summary>Who annotates in the campaign: the two people of the case first.</summary>
    internal IReadOnlyList<long> People { get; }

    internal IReadOnlyList<long> Items { get; }

    internal long First => People[0];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [SuppressMessage("Reliability", "CA2000", Justification = "The world goes to the case that is returned, which disposes it.")]
    internal static async Task<RedistributionCase> CreateAsync(int morePeople = 1, int moreItems = 6)
    {
        var ready = await CampaignCase.CreateAsync();
        var names = Enumerable.Range(1, morePeople).Select(number => $"zqx-anotadora-extra-{number}").ToList();
        await ready.World.Content.Database.RunAsOwnerAsync(
            [.. names.Select(name => $"INSERT INTO public.person (name, function_name) VALUES ('{name}', 'Anotação')"), .. SeededGrants.FollowingTheRegistry]);
        List<long> people = [ready.World.First, ready.World.Second];
        foreach (var name in names)
        {
            people.Add(await ready.World.Content.PersonAsync(name));
        }

        var (_, more) = await ready.World.MaterialAsync("comment", moreItems, covered: false);
        return new RedistributionCase(ready, people, [.. ready.Comments, .. more]);
    }

    /// <summary>Opens the campaign over everything of the case, with the percentage of pairs given, and answers its identifier.</summary>
    internal async Task<long> OpenAsync(int pairPercent)
    {
        Assert.Equal(CampaignOutcome.Done, (await Ready.OpenAsync(Ready.Declared with { People = People, PairPercent = pairPercent })).Outcome);
        return (await Ready.LatestAsync()).Id;
    }

    internal async Task<AssignmentBoard> BoardAsync() => Assert.IsType<AssignmentBoard>(await Assignments.BoardAsync(1, Token));

    /// <summary>Draws again what the board says was left, as the curator who has just seen it.</summary>
    internal async Task<CampaignResult> RedistributeAsync(long campaign) =>
        await Assignments.RedistributeAsync(Ready.Curator, campaign, (await BoardAsync()).Division, Token);

    /// <summary>Puts the end of the grant of the person in the past, as the time does, with the daily round still to come; answers the grant.</summary>
    internal async Task<string> ExpireAsync(long person)
    {
        _ = await Ready.World.Content.AsSuperuserAsync(
            "ALTER TABLE public.domain_grant DISABLE TRIGGER domain_grant_only_revoked; UPDATE public.domain_grant SET granted_at = now() - interval '2 days', expires_at = now() - interval '1 day' "
            + $"WHERE person_id = {person} AND domain_id = 1; ALTER TABLE public.domain_grant ENABLE ALWAYS TRIGGER domain_grant_only_revoked");
        return await ReadAsync($"SELECT max(id)::text FROM public.domain_grant WHERE person_id = {person} AND domain_id = 1");
    }

    /// <summary>The items the person was given under the seed, or under every one but it, in the order of their work.</summary>
    internal async Task<IReadOnlyList<long>> GivenAsync(long person, string seed, bool under = true)
    {
        var listed = await ReadAsync(
            $"SELECT coalesce(string_agg(item_id::text, ',' ORDER BY position), '') FROM content.assignment WHERE person_id = {person} AND (seed = '{seed}') = {(under ? "true" : "false")}");
        return [.. listed.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(item => long.Parse(item, CultureInfo.InvariantCulture))];
    }

    internal async Task<string> SeedAsync(long campaign) => await ReadAsync($"SELECT seed FROM content.campaign WHERE id = {campaign}");

    internal async Task<string> LabelAsync(long campaign, long person) => await ReadAsync($"SELECT label FROM content.campaign_person WHERE campaign_id = {campaign} AND person_id = {person}");

    /// <summary>The one text the statement answers, read by the system, who sees what each person did.</summary>
    internal async Task<string> ReadAsync(string statement) =>
        Assert.IsType<string>(await Ready.World.AsAsync(ContentActor.Of(SystemWork.Assignment), statement));

    /// <summary>The events of the kind the chain holds, in order: what they are about, the step, the reason, the reference and who acted.</summary>
    internal Task<IReadOnlyList<string>> EventsAsync(string step) => Ready.World.Content.Database.FirstColumnAsOwnerAsync(
        "SELECT concat_ws('|', item_kind, item_id, step, reason, coalesce(reference, '-'), actor_person_id) FROM public.custody_event "
        + $"WHERE step = '{step}' ORDER BY sequence");

    public ValueTask DisposeAsync() => Ready.DisposeAsync();
}
