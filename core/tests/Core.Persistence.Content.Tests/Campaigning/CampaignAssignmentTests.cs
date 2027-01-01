using System.Globalization;
using Core.Agreement;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>
/// The opening of a campaign draws who annotates what from a seed it keeps, so that the draw is redone from what is stored; nobody is given again what they read in a campaign before, and
/// each person goes by a code of that campaign alone.
/// </summary>
[Trait("Category", "Database")]
public sealed class CampaignAssignmentTests
{
    private const string Codes = "SELECT string_agg(person_id || '=' || label, ',' ORDER BY person_id) FROM content.campaign_person WHERE campaign_id = @campaign";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task OpeningDrawsAndRecordsTheSeed()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var (_, more) = await ready.World.MaterialAsync("comment", 6, covered: false);
        var readers = ready.Comments.Concat(more).ToDictionary(item => item, IReadOnlySet<long> (_) => new HashSet<long>());

        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { PairPercent = 50 })).Outcome);

        var campaign = (await ready.LatestAsync()).Id;
        var seed = Assert.IsType<string>(await ready.World.Content.InDomainAsync(1, "SELECT seed FROM content.campaign"));
        var redone = CampaignDraw.Of(new DrawSeed(seed, await CampaignCase.ItemCodesAsync(ready.World)), await CodesAsync(ready, campaign), readers, 50);
        Assert.Equal(
            (string.Join(',', redone[ready.World.First]), string.Join(',', redone[ready.World.Second])),
            (await ready.World.MineAsync(ready.World.First), await ready.World.MineAsync(ready.World.Second)));
        Assert.Equal(12, redone.Values.Sum(items => items.Count));
        Assert.Equal(
            $"12|{campaign}|1|{seed}|{ready.World.Curator}",
            await ready.World.Content.InDomainAsync(
                ContentActor.Person(ready.World.Curator),
                1,
                "SELECT concat_ws('|', count(*), string_agg(DISTINCT campaign_id::text, ','), string_agg(DISTINCT passage::text, ','), string_agg(DISTINCT seed, ','), "
                + "string_agg(DISTINCT made_by::text, ',')) FROM content.assignment"));
        Assert.Equal(
            new[] { ready.World.First, ready.World.Second }.Order().Select(person => $"campaign|{campaign}|assignment_made|administrative_act|pessoa/{person}|{ready.World.Curator}"),
            (await ready.World.EventsAsync()).Order(StringComparer.Ordinal));
    }

    [DatabaseFact]
    public async Task WhoGetsNoItemHasNoAssignmentInTheChain()
    {
        await using var ready = await CampaignCase.CreateAsync();

        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { Form = "document", PairPercent = 0 })).Outcome);

        // One item and nothing in pairs: only one of the two gets it.
        var campaign = (await ready.LatestAsync()).Id;
        var drawn = await ready.World.MineAsync(ready.World.First) == string.Empty ? ready.World.Second : ready.World.First;
        Assert.Equal([$"campaign|{campaign}|assignment_made|administrative_act|pessoa/{drawn}|{ready.World.Curator}"], await ready.World.EventsAsync());
    }

    [DatabaseFact]
    public async Task LabelCarriesNothingOfThePerson()
    {
        await using var ready = await CampaignCase.CreateAsync();

        var codes = await CodesAsync(ready, (await ready.OpenedAsync()).Id);

        // Three and three of an alphabet without 0, 1, I nor O, drawn: no room for a number of the registry nor for a name of the tests.
        Assert.Equal([ready.World.First, ready.World.Second], codes.Keys.Order());
        Assert.All(codes.Values, code => Assert.Matches("^[A-HJ-NP-Z2-9]{3}-[A-HJ-NP-Z2-9]{3}$", code));
        Assert.Equal(2, codes.Values.Distinct(StringComparer.Ordinal).Count());
        var chain = string.Join('\n', await ready.World.Content.Database.FirstColumnAsOwnerAsync("SELECT to_jsonb(e)::text FROM public.custody_event e"));
        Assert.All(codes.Values, code => Assert.DoesNotContain(code, chain, StringComparison.Ordinal));
        Assert.Equal(
            codes[ready.World.First],
            await ready.World.AsAsync(ContentActor.Person(ready.World.First), "SELECT string_agg(label, ',') FROM content.campaign_person"));
    }

    [DatabaseFact]
    public async Task SamePersonHasAnotherLabelInAnotherCampaign()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var first = await ready.OpenedAsync();
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync(first.Id));
        var second = await ready.OpenedAsync();

        var (before, after) = (await CodesAsync(ready, first.Id), await CodesAsync(ready, second.Id));

        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        Assert.Empty(before.Values.Intersect(after.Values, StringComparer.Ordinal));
    }

    [DatabaseFact]
    public async Task CampaignKeepsHowManyItemsCouldBePaired()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var (_, more) = await ready.World.MaterialAsync("comment", 6, covered: false);
        var first = await ready.OpenedAsync();
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(ready.World, ready.Comments[0], ready.World.First));
        await AnnotateASpanAsync(ready, ready.Comments[1]);
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync(first.Id));

        var tooMany = await ready.OpenAsync(ready.Declared with { PairPercent = 76 });
        var largest = await ready.Campaigns.GroundAsync(ready.Curator, ready.Declared, CampaignCase.Setting, Token);
        var opened = await ready.OpenAsync(ready.Declared with { PairPercent = 75 });

        Assert.Equal((CampaignOutcome.Defective, CampaignOutcome.Done), (tooMany.Outcome, opened.Outcome));
        Assert.Equal([CampaignDefect.TooFewToPair], tooMany.Defects);
        Assert.Equal((6, 75), (largest.Pairable, largest.LargestShare));
        Assert.Equal("8,6", await ready.World.Content.InDomainAsync(1, "SELECT string_agg(pairable::text, ',' ORDER BY id) FROM content.campaign"));

        // What the person read, whole or in a span, goes once and to the other.
        Assert.Empty((await MineAsync(ready, ready.World.First)).Intersect(ready.Comments));
        Assert.Equal(ready.Comments.Order(), (await MineAsync(ready, ready.World.Second)).Intersect(ready.Comments).Order());
        Assert.Equal(more.Order(), (await MineAsync(ready, ready.World.First)).Intersect(await MineAsync(ready, ready.World.Second)).Order());
    }

    [DatabaseFact]
    public async Task ItemReadInATrialIsNotNewToWhoReadIt()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var first = await ready.OpenedAsync();
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(ready.World, ready.Comments[0], ready.World.First));
        _ = await ready.World.Content.AsSuperuserAsync(CampaignCase.ToTrial);
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync(first.Id));

        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { PairPercent = 0 })).Outcome);

        Assert.Equal("2,1", await ready.World.Content.InDomainAsync(1, "SELECT string_agg(pairable::text, ',' ORDER BY id) FROM content.campaign"));
        Assert.Equal([ready.Comments[0]], await MineAsync(ready, ready.World.Second));
    }

    [DatabaseFact]
    public async Task ItemReadWithNoSpanMarkedIsNotNewToWhoReadIt()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var first = await ready.OpenedAsync();
        await ReadWithNoSpanAsync(ready, ready.Comments[0]);
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync(first.Id));

        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { PairPercent = 0 })).Outcome);

        Assert.Equal("2,1", await ready.World.Content.InDomainAsync(1, "SELECT string_agg(pairable::text, ',' ORDER BY id) FROM content.campaign"));
        Assert.Equal([ready.Comments[0]], await MineAsync(ready, ready.World.Second));
    }

    private static async Task<IReadOnlyDictionary<long, string>> CodesAsync(CampaignCase ready, long campaign)
    {
        var listed = Assert.IsType<string>(await ready.World.Content.InDomainAsync(ContentActor.Person(ready.World.Curator), 1, Codes, ("campaign", campaign)));
        return listed.Split(',').Select(line => line.Split('=')).ToDictionary(part => long.Parse(part[0], CultureInfo.InvariantCulture), part => part[1]);
    }

    private static async Task<IReadOnlyList<long>> MineAsync(CampaignCase ready, long person) =>
        [.. (await ready.World.MineAsync(person)).Split(',').Select(item => long.Parse(item, CultureInfo.InvariantCulture))];

    private static async Task ReadWithNoSpanAsync(CampaignCase ready, long item)
    {
        var source = ready.World.Content.DataSource;
        var annotations = new Annotations(source, TimeProvider.System, SeededAnnotations.Alike);
        var clearance = Assert.NotNull(await annotations.ClearanceOfAsync(ready.World.First, 1, item, Token));
        var header = SeededAnnotations.HeaderOf(await SeededAnnotations.InOpenCampaignAsync(source, SeededAnnotations.Row(1, ready.World.First, item)));
        Assert.Equal(AnnotationOutcome.Recorded, (await annotations.RecordReadingAsync(new SpanReading(header, clearance, []), Token)).Outcome);
    }

    private static async Task AnnotateASpanAsync(CampaignCase ready, long item)
    {
        var source = ready.World.Content.DataSource;
        var clearance = Assert.NotNull(await new Annotations(source, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(ready.World.First, 1, item, Token));
        var marked = SeededAnnotations.Row(1, ready.World.First, item) with { Span = new AnnotationSpan(0, 5, clearance) };
        Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, marked)).Outcome);
    }
}
