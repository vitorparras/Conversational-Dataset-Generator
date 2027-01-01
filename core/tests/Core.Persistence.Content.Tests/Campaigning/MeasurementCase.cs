using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Host.Campaigning;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A campaign open over four comments, or as many as the test asks for, each drawn for the same two people, a person who evaluates the domain, and the piece of production that measures.</summary>
internal sealed class MeasurementCase : IAsyncDisposable
{
    internal const string CategoryA = "zqx-cat-a";
    internal const string CategoryB = "zqx-cat-b";

    /// <summary>The reason the case gives for not deciding.</summary>
    internal const string Undecided = "contexto-insuficiente";

    /// <summary>The limit of the small slice in the case, unless the test gives another.</summary>
    internal const int Limit = 2;

    private readonly CampaignCase opened;
    private readonly int limit;
    private readonly ReadinessOpinions opinions;

    private MeasurementCase(CampaignCase opened, long evaluator, IReadOnlyList<long> items, int limit)
    {
        (this.opened, Evaluator, Items, this.limit) = (opened, evaluator, items, limit);
        Measurements = new Measurements(World.Content.DataSource, TimeProvider.System, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling);
        opinions = new ReadinessOpinions(World.Content.DataSource, TimeProvider.System, CampaignOpinion.Judge, CampaignReadingsMeasure.Measure, ToldMeasurement.Telling);
    }

    internal Measurements Measurements { get; }

    internal long Evaluator { get; }

    internal IReadOnlyList<long> Items { get; }

    internal AssignmentWorld World => opened.World;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [SuppressMessage("Reliability", "CA2000", Justification = "The case of the campaign goes to the one that is returned, which disposes it.")]
    internal static async Task<MeasurementCase> CreateAsync(int items = 4, int limit = Limit)
    {
        var opened = await CampaignCase.CreateAsync();
        await opened.World.Content.Database.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-avaliadora', 'Avaliação')", .. SeededGrants.FollowingTheRegistry]);
        var (_, more) = await opened.World.MaterialAsync("comment", items - opened.Comments.Count, covered: false);
        return new MeasurementCase(opened, await opened.World.Content.PersonAsync("zqx-avaliadora"), [.. opened.Comments, .. more], limit);
    }

    /// <summary>Opens a campaign over the comments, after closing the one that is open; the first gives every item to the pair, a later one half, since a pair only comes from what neither read.</summary>
    internal async Task<Campaign> OpenAsync(bool suggestion = false, int repeatPercent = 0)
    {
        var declared = opened.Declared with { Suggestion = suggestion, RepeatPercent = repeatPercent };
        if (await opened.Campaigns.LatestAsync(1, Token) is { } last)
        {
            Assert.Equal(CampaignOutcome.Done, await opened.CloseAsync(last.Id));
            declared = declared with { PairPercent = 50 };
        }

        Assert.Equal(CampaignOutcome.Done, (await opened.OpenAsync(declared)).Outcome);
        return await opened.LatestAsync();
    }

    /// <summary>Records what the person read in the item, and answers its identifier.</summary>
    internal async Task<long> ReadAsync(int item, long person, string category = CategoryA, long? corrects = null)
    {
        var result = await CampaignCase.RecordAsync(World, SeededAnnotations.Row(1, person, Items[item], category) with { Corrects = corrects });
        Assert.Equal(AnnotationOutcome.Recorded, result.Outcome);
        return Assert.IsType<long>(result.Id);
    }

    /// <summary>Records the same reading of each item by the two people.</summary>
    internal async Task AgreeAsync(params int[] items)
    {
        foreach (var item in items)
        {
            _ = await ReadAsync(item, World.First);
            _ = await ReadAsync(item, World.Second);
        }
    }

    /// <summary>Records the readings of each item apart, by the two people.</summary>
    internal async Task DivergeAsync(params int[] items)
    {
        foreach (var item in items)
        {
            _ = await ReadAsync(item, World.First);
            _ = await ReadAsync(item, World.Second, CategoryB);
        }
    }

    /// <summary>Resolves the divergences open, as many as expected, each by the first reading.</summary>
    internal async Task ResolveAsync(int expected)
    {
        var divergences = new Divergences(World.Content.DataSource, TimeProvider.System);
        var open = (await divergences.QueueAsync(1, World.Arbiter, new DivergenceRequest(1, 50), Token)).Open;
        Assert.Equal(expected, open.Count);
        foreach (var divergence in open)
        {
            var resolved = await divergences.ResolveAsync(new DivergenceResolution(1, World.Arbiter, divergence.Id, ResolutionMotive.Other) { ChosenReading = 1 }, Token);
            Assert.Equal(ResolutionOutcome.Resolved, resolved.Outcome);
        }
    }

    /// <summary>Records that the person did not decide the item.</summary>
    internal async Task UndecidedAsync(int item, long person)
    {
        var row = SeededAnnotations.Row(1, person, Items[item]) with
        {
            Categories = null,
            Principal = null,
            PrincipalDerived = null,
            AxisValues = null,
            UndecidedReason = Undecided,
        };
        Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(World, row)).Outcome);
    }

    /// <summary>Records the item decided by one of the two and not by the other, and resolves it, the only divergence open, by the reading that did not decide or by the one that did.</summary>
    internal async Task HalfDecidedAsync(int item, bool choosesTheUndecided)
    {
        _ = await ReadAsync(item, World.First);
        await UndecidedAsync(item, World.Second);
        var divergences = new Divergences(World.Content.DataSource, TimeProvider.System);
        var open = Assert.Single((await divergences.QueueAsync(1, World.Arbiter, new DivergenceRequest(1, 50), Token)).Open);
        var shown = Assert.IsType<BlindDivergence>(await divergences.ReadAsync(1, open.Id, World.Arbiter, Token));
        var place = shown.Readings.Index().Single(reading => reading.Item.UndecidedReason is not null == choosesTheUndecided).Index + 1;

        var resolved = await divergences.ResolveAsync(new DivergenceResolution(1, World.Arbiter, open.Id, ResolutionMotive.Other) { ChosenReading = place }, Token);

        Assert.Equal(ResolutionOutcome.Resolved, resolved.Outcome);
    }

    internal async Task<MeasurementOutcome> MeasureAsync(long campaign, bool everyReplicated = false, long? person = null) =>
        (await Measurements.MeasureAsync(new CampaignAct(1, person ?? Evaluator), new MeasurementRequest([campaign], everyReplicated, limit), Token)).Outcome;

    /// <summary>The measurements kept of the campaign, the last first, read by who evaluates.</summary>
    internal async Task<IReadOnlyList<Measurement>> KeptAsync(long campaign)
    {
        var series = await SeriesAsync(campaign, Evaluator);
        Assert.Equal(SeriesOutcome.Read, series.Outcome);
        return series.Measurements;
    }

    internal Task<MeasurementSeries> SeriesAsync(long campaign, long person) => Measurements.OfCampaignAsync(new CampaignAct(1, person), campaign, Token);

    internal async Task CloseAsync(long campaign) => Assert.Equal(CampaignOutcome.Done, await opened.CloseAsync(campaign));

    internal async Task EmptyAsync(int item)
    {
        var emptied = await World.Content.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(World.Curator), 1, Items[item], EmptyingMotive.ContractRequirement, "PROT-2026/0042"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, emptied.Outcome);
    }

    internal Task<OpinionOutcome> IssueAsync(long campaign, long? person = null) => opinions.IssueAsync(new CampaignAct(1, person ?? Evaluator), campaign, limit, Token);

    internal Task<OpinionReading> OpinionsAsync(long person) => opinions.LatestAsync(new CampaignAct(1, person), Token);

    /// <summary>The number of the grant of the person in the domain of the case.</summary>
    internal async Task<long> GrantAsync(long person) => long.Parse(
        Assert.Single(await World.Content.Database.FirstColumnAsOwnerAsync(
            string.Create(CultureInfo.InvariantCulture, $"SELECT max(id)::text FROM public.domain_grant WHERE person_id = {person} AND domain_id = 1"))),
        CultureInfo.InvariantCulture);

    /// <summary>The events of the readings of the counts and of the measurements the chain holds, in order: the domain, the reason, the grant with the slice and who read.</summary>
    internal Task<IReadOnlyList<string>> ReadingsAsync() => World.Content.Database.FirstColumnAsOwnerAsync(
        "SELECT concat_ws('|', item_kind, item_id, reason, reference, actor_person_id) FROM public.custody_event WHERE step = 'metrics_read' ORDER BY sequence");

    /// <summary>The events of the measurements the chain holds, in order: the measurement, the step, the reason, the grant and who acted.</summary>
    internal Task<IReadOnlyList<string>> EventsAsync() => World.Content.Database.FirstColumnAsOwnerAsync(
        "SELECT concat_ws('|', item_id, step, reason, reference, actor_person_id) FROM public.custody_event WHERE item_kind = 'measurement' ORDER BY sequence");

    public ValueTask DisposeAsync() => opened.DisposeAsync();
}
