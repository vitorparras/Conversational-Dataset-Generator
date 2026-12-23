using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Agreement;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Rerun;
using Core.Persistence.Custody.Chain;
using Core.Persistence.People;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using NpgsqlTypes;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A campaign open over two comments, each drawn for the same two people, and the piece of production that resolves what they diverge in.</summary>
internal sealed class DivergenceCase : IAsyncDisposable
{
    internal const string CategoryA = "zqx-cat-a";
    internal const string CategoryB = "zqx-cat-b";

    private readonly CampaignCase opened;

    private DivergenceCase(CampaignCase opened, Campaign campaign)
    {
        (this.opened, Campaign) = (opened, campaign);
        Divergences = new Divergences(World.Content.DataSource, TimeProvider.System);
    }

    internal Campaign Campaign { get; }

    internal Divergences Divergences { get; }

    internal AssignmentWorld World => opened.World;

    /// <summary>The item the two people read.</summary>
    internal long Item => opened.Comments[0];

    /// <summary>The item nobody read yet.</summary>
    internal long Other => opened.Comments[1];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ContentActor Assigning => ContentActor.Of(SystemWork.Assignment);

    [SuppressMessage("Reliability", "CA2000", Justification = "The case of the campaign goes to the one that is returned, which disposes it.")]
    internal static async Task<DivergenceCase> CreateAsync(CampaignStop stop = CampaignStop.OnDate, int repeatPercent = 0)
    {
        var opened = await CampaignCase.CreateAsync();
        var declared = opened.Declared with { RepeatPercent = repeatPercent, Stop = stop, StopOn = stop == CampaignStop.OnDate ? opened.Declared.StopOn : null };
        Assert.Equal(CampaignOutcome.Done, (await opened.OpenAsync(declared)).Outcome);
        return new DivergenceCase(opened, await opened.LatestAsync());
    }

    /// <summary>Records the reading of the item by the person, and answers its identifier.</summary>
    internal async Task<long> ReadAsync(long item, long person, string category = CategoryA)
    {
        var result = await CampaignCase.RecordAsync(World, SeededAnnotations.Row(1, person, item, category));
        Assert.Equal(AnnotationOutcome.Recorded, result.Outcome);
        return Assert.IsType<long>(result.Id);
    }

    /// <summary>Records the two readings of the item, in different categories, and answers them with the divergence they opened.</summary>
    internal async Task<(long First, long Second, long Divergence)> DivergeAsync()
    {
        var (first, second) = (await ReadAsync(Item, World.First), await ReadAsync(Item, World.Second, CategoryB));
        return (first, second, Assert.IsType<long>((await StandingOfAsync(Item)).DivergenceId));
    }

    /// <summary>Gives the item the two people read to one more person who annotates, who has yet to read it; the campaign also gets the document, so it has three items.</summary>
    internal async Task GiveToAThirdPersonAsync()
    {
        const string Name = "zqx-anotadora-c";
        await World.Content.Database.RunAsOwnerAsync([$"INSERT INTO public.person (name, function_name) VALUES ('{Name}', 'Anotação')", .. SeededGrants.FollowingTheRegistry]);
        await SeededCampaigns.CoverAsync(World.Content.Database.AppConnectionString, 1);
        Assert.NotEqual(0, await SeededAssignments.GiveAsync(World.Content.DataSource, 1, World.Curator, await World.Content.PersonAsync(Name), Item));
    }

    /// <summary>Where each item of the campaign stands, as the counts of the campaign are made over it.</summary>
    internal async Task<IReadOnlyList<Standing>> StandingsAsync()
    {
        await using var transaction = await ContentTransaction.BeginAsync(World.Content.DataSource, Assigning, 1, Token);
        return await RerunRows.RowsAsync(
            transaction.AsCustodyScope(),
            ContentQueries.ReadCampaignStandings,
            [new("campaign", NpgsqlDbType.Bigint, Campaign.Id), new("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation)],
            row => new Standing(row.GetInt64(0), row.IsDBNull(1) ? null : row.GetInt64(1), row.IsDBNull(2) ? null : row.GetBoolean(2), row.GetBoolean(3), row.GetBoolean(4)),
            Token);
    }

    internal async Task<Standing> StandingOfAsync(long item) => Assert.Single(await StandingsAsync(), standing => standing.ItemId == item);

    /// <summary>What waits for the person in the domain, in the page asked, of as many as given.</summary>
    internal Task<WaitingDivergences> QueueAsync(long person, int domain = 1, int page = 1, int size = 50) => Divergences.QueueAsync(domain, person, new DivergenceRequest(page, size), Token);

    /// <summary>Resolves the divergence by the person who arbitrates in the world, or by the one given, with the reading chosen by the number of its annotation.</summary>
    internal async Task<ResolutionOutcome> ResolveAsync(long divergence, ResolutionMotive motive, long? chosen = null, string? reason = null, long? person = null)
    {
        var place = chosen is { } annotation ? await PlaceOfAsync(divergence, annotation) : (int?)null;
        return await DecideAsync(divergence, motive, place, reason, person);
    }

    /// <summary>As <see cref="ResolveAsync"/>, with the reading chosen by the place it is shown in, as the screen asks for it.</summary>
    internal async Task<ResolutionOutcome> DecideAsync(long divergence, ResolutionMotive motive, int? place = null, string? reason = null, long? person = null) =>
        (await Divergences.ResolveAsync(new DivergenceResolution(1, person ?? World.Arbiter, divergence, motive) { ChosenReading = place, UndecidedReason = reason }, Token)).Outcome;

    /// <summary>The place the annotation is shown in; three, which no reading has, for an annotation the divergence is not between.</summary>
    private async Task<int> PlaceOfAsync(long divergence, long annotation) => (int)(await World.AsAsync(
        Assigning,
        string.Create(
            CultureInfo.InvariantCulture,
            $"SELECT coalesce((SELECT CASE WHEN (d.first_annotation_id = {annotation}) = public.divergence_lower_first(d.id) THEN 1 ELSE 2 END FROM content.divergence d "
            + $"WHERE d.id = {divergence} AND {annotation} IN (d.first_annotation_id, d.second_annotation_id)), 3)")))!;

    /// <summary>The campaign, as its screen reads it.</summary>
    internal Task<Campaign> LatestAsync() => opened.LatestAsync();

    internal Task<CampaignOutcome> CloseAsync() => opened.CloseAsync(Campaign.Id);

    /// <summary>Empties the item the two people read.</summary>
    internal async Task EmptyAsync()
    {
        var emptied = await World.Content.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(World.Curator), 1, Item, EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
    }

    /// <summary>The value the statement answers to the work of the system in the domain.</summary>
    internal async Task<string?> SeenAsync(string statement) => await World.AsAsync(Assigning, statement) as string;

    /// <summary>The independent readings of the campaign, as the measures of the agreement take them.</summary>
    internal async Task<IReadOnlyList<ItemReading>> MeasuredAsync()
    {
        await using var transaction = await ContentTransaction.BeginAsync(World.Content.DataSource, Assigning, 1, Token);
        CustodyScope scope = transaction.AsCustodyScope();
        List<ItemReading> readings = [];
        foreach (var item in opened.Comments)
        {
            readings.AddRange((await DivergenceOpening.ReadingsAsync(scope, Campaign.Id, item, Token)).Select(reading => CampaignCase.ReadingOf(reading, item)));
        }

        return readings;
    }

    public ValueTask DisposeAsync() => opened.DisposeAsync();

    /// <summary>An item of the campaign: its divergence, whether the resolution chose a reading, whether everyone it is with read it and whether any independent reading decided.</summary>
    internal sealed record Standing(long ItemId, long? DivergenceId, bool? Chose, bool Read, bool Decided);
}
