using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>Who arbitrates reads the two readings of a divergence from one function of the database, which tells nothing of whose they are, and reaches no annotation by any other way.</summary>
[Trait("Category", "Database")]
public sealed class BlindArbitrationTests
{
    private const string Reached = "SELECT (SELECT count(*) FROM content.annotation) || ',' || (SELECT count(*) FROM content.annotation_support)";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ArbitrationReadingCarriesNoAuthorNorMoment()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (_, _, divergence) = await ready.DivergeAsync();
        var arbiter = ContentActor.Person(ready.World.Arbiter);

        var told = await ready.World.AsAsync(
            arbiter,
            Text($"SELECT (SELECT string_agg(k, ',' ORDER BY k) FROM jsonb_object_keys(to_jsonb(b)) k) FROM public.arbitration_readings({divergence}) b WHERE b.place = 1"));
        var kept = await ready.World.AsAsync(
            arbiter,
            "SELECT current_setting('app.actor', true) || '|' || coalesce(current_setting('app.event_domain_probe', true), '')",
            Text($"SELECT * FROM public.arbitration_readings({divergence})"));

        Assert.Equal(
            "axis_values,categories,outcome,place,principal,principal_derived,support_ends,support_stale,support_starts,support_whole,undecided_reason", told);
        Assert.Equal(Text($"person:{ready.World.Arbiter}|"), kept);
    }

    [DatabaseFact]
    public async Task ArbitrationReachesNoAnnotationDirectly()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await DivergeWithSupportAsync(ready);

        var before = await ready.World.AsAsync(ContentActor.Person(ready.World.Arbiter), Reached);
        Assert.Equal(ResolutionOutcome.Resolved, await ready.ResolveAsync(divergence, ResolutionMotive.Other, first));
        var after = await ready.World.AsAsync(ContentActor.Person(ready.World.Arbiter), Reached);

        Assert.Equal(("0,0", "0,0", "2,3"), ((string?)before, (string?)after, await ready.SeenAsync(Reached)));
    }

    [DatabaseFact]
    public async Task OnlyWhoArbitratesAndAnnotatedNothingOfTheItemIsAnswered()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (_, _, divergence) = await ready.DivergeAsync();
        var statement = Counting(divergence);
        var byArbiter = await ready.World.AsAsync(ContentActor.Person(ready.World.Arbiter), statement);
        var byCurator = await ready.World.AsAsync(ContentActor.Person(ready.World.Curator), statement);
        var byAnnotator = await ready.World.AsAsync(ContentActor.Person(ready.World.First), statement);
        var bySystem = await ready.World.AsAsync(ContentActor.Of(SystemWork.Assignment), statement);
        await PromoteAsync(ready);

        var byAuthor = await ready.World.AsAsync(ContentActor.Person(ready.World.First), statement);

        Assert.Equal([2L, 0L, 0L, 0L, 0L], [byArbiter, byCurator, byAnnotator, bySystem, byAuthor]);
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadingsOfWhatIsNotOpenAnyMoreAreNotAnswered(bool resolves)
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await ready.DivergeAsync();
        _ = resolves ? await ready.ResolveAsync(divergence, ResolutionMotive.Other, first) : await EmptiedAsync(ready);

        var answered = await ready.World.AsAsync(ContentActor.Person(ready.World.Arbiter), Counting(divergence));

        Assert.Equal(0L, answered);
        Assert.Equal(resolves, (await ready.Divergences.ReadAsync(1, divergence, ready.World.Arbiter, Token))?.Resolved ?? false);
    }

    [DatabaseFact]
    public async Task SecondResolutionIsRefused()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, second, divergence) = await ready.DivergeAsync();
        Assert.Equal(ResolutionOutcome.Resolved, await ready.ResolveAsync(divergence, ResolutionMotive.Other, first));

        var refusal = await ready.World.RefusalAsync(ContentActor.Person(ready.World.Arbiter), Resolving(divergence, second, first, ready.World.Arbiter));

        Assert.Equal($"{PostgresErrorCodes.UniqueViolation}:resolution_once", refusal);
        Assert.Equal(ResolutionOutcome.AlreadyResolved, await ready.DecideAsync(divergence, ResolutionMotive.NeitherFits));
    }

    [DatabaseFact]
    public async Task ResolutionOfAnEmptiedItemIsRefusedByTheDatabase()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, second, divergence) = await ready.DivergeAsync();
        await ready.EmptyAsync();

        var refusal = await ready.World.RefusalAsync(ContentActor.Person(ready.World.Arbiter), Resolving(divergence, first, second, ready.World.Arbiter));

        Assert.Equal("CE007:resolution_of_item_with_text", refusal);
    }

    [DatabaseFact]
    public async Task ReadingsComeInTheOrderDrawnFromTheSeedAndTheOneChosenIsTheOneShown()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, second, divergence) = await ready.DivergeAsync();
        var seed = await ready.SeenAsync("SELECT seed FROM content.campaign");
        var lowerFirst = SHA256.HashData(Encoding.UTF8.GetBytes(Text($"{seed}:arbitration:{divergence}")))[0] % 2 == 0;
        (string Category, long Chosen, long Refused)[] shown = [(DivergenceCase.CategoryA, first, second), (DivergenceCase.CategoryB, second, first)];
        var expected = lowerFirst ? shown : [shown[1], shown[0]];

        var read = await ready.Divergences.ReadAsync(1, divergence, ready.World.Arbiter, Token);
        Assert.NotNull(read);
        Assert.Equal(ResolutionOutcome.Resolved, await ready.DecideAsync(divergence, ResolutionMotive.Other, place: 2));

        Assert.Equal([.. expected.Select(reading => (string?)reading.Category)], read.Readings.Select(reading => reading.Principal));
        Assert.Equal(
            Text($"{expected[1].Chosen},{expected[1].Refused}"), await ready.SeenAsync("SELECT concat_ws(',', chosen_annotation_id, refused_annotation_id) FROM content.resolution"));
    }

    [DatabaseFact]
    public async Task ReadingComesWholeWithItsSupportAndWhatOfItIsStale()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (_, _, divergence) = await DivergeWithSupportAsync(ready);
        _ = await ready.World.Content.AsSuperuserInDomainAsync(1, "UPDATE content.annotation_support SET stale_at = now() WHERE span_start = 7");

        var read = await ready.Divergences.ReadAsync(1, divergence, ready.World.Arbiter, Token);
        Assert.NotNull(read);

        var (ofA, ofB) = (Assert.Single(read.Readings, reading => reading.Principal == DivergenceCase.CategoryA), Assert.Single(read.Readings, reading => reading.Principal == DivergenceCase.CategoryB));
        Assert.Equal([new BlindSupport(0, 6, Stale: false), new BlindSupport(7, 10, Stale: true)], ofA.Support);
        Assert.Equal([new BlindSupport(0, 6, Stale: false)], ofB.Support);
        Assert.Equal((DivergenceCase.CategoryA, "alto", null), (Assert.Single(ofA.Categories), ofA.Axes["zqx-eixo"], ofA.UndecidedReason));
        Assert.Equal((ready.Item, 1, "categories"), (read.Open.ItemId, read.Open.Campaign, Assert.Single(read.Open.Differs)));
        Assert.Equal(["contexto-insuficiente", "fora-da-taxonomia"], read.UndecidedReasons);
    }

    [DatabaseFact]
    public async Task QueueTellsTheOldestFirstAndLeavesOutWhatThePersonAnnotated()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (_, _, divergence) = await ready.DivergeAsync();
        _ = await ready.ReadAsync(ready.Other, ready.World.First);
        _ = await ready.ReadAsync(ready.Other, ready.World.Second, DivergenceCase.CategoryB);

        var queued = await ready.QueueAsync(ready.World.Arbiter);
        await PromoteAsync(ready);
        var ofAuthor = await ready.QueueAsync(ready.World.First);

        Assert.Equal([ready.Item, ready.Other], queued.Open.Select(open => open.ItemId));
        Assert.Equal((divergence, 1), (queued.Open[0].Id, queued.Open[0].Campaign));
        Assert.Empty(queued.Undecidable);
        Assert.Empty(ofAuthor.Open);
        Assert.Empty(ofAuthor.ByCampaign);
        Assert.Null(await ready.Divergences.ReadAsync(1, divergence, ready.World.First, Token));
    }

    [DatabaseTheory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(int.MaxValue, 2)]
    public async Task QueueIsReadAPageAtATimeWithTheTotalOfAll(int asked, int page)
    {
        await using var ready = await DivergenceCase.CreateAsync();
        _ = await ready.DivergeAsync();
        _ = await ready.ReadAsync(ready.Other, ready.World.First);
        _ = await ready.ReadAsync(ready.Other, ready.World.Second, DivergenceCase.CategoryB);
        var whole = await ready.QueueAsync(ready.World.Arbiter);

        var queued = await ready.QueueAsync(ready.World.Arbiter, page: asked, size: 1);

        Assert.Equal((1, 1), (whole.Page, whole.PageCount));
        Assert.Equal((page, 2), (queued.Page, queued.PageCount));
        Assert.Equal(whole.Open[page - 1].Id, Assert.Single(queued.Open).Id);
        Assert.Equal([new CampaignDivergences(1, 2, whole.Open[0].OpenedAt)], queued.ByCampaign);
    }

    [DatabaseFact]
    public async Task SecondPageOfTwoStartsAfterTheTwoOfTheFirst()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var last = await ready.World.ItemAsync();
        foreach (var person in new[] { ready.World.First, ready.World.Second })
        {
            Assert.NotEqual(0, await ready.World.AssignAsync(last, person));
        }

        foreach (var item in new[] { ready.Item, ready.Other, last })
        {
            _ = await ready.ReadAsync(item, ready.World.First);
            _ = await ready.ReadAsync(item, ready.World.Second, DivergenceCase.CategoryB);
        }

        var queued = await ready.QueueAsync(ready.World.Arbiter, page: 2, size: 2);

        Assert.Equal((2, 2), (queued.Page, queued.PageCount));
        Assert.Equal(last, Assert.Single(queued.Open).ItemId);
    }

    [DatabaseFact]
    public async Task UndecidableLeavesTheQueueAndIsCountedByItsReason()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (_, _, divergence) = await ready.DivergeAsync();
        _ = await ready.ReadAsync(ready.Other, ready.World.First);
        _ = await ready.ReadAsync(ready.Other, ready.World.Second, DivergenceCase.CategoryB);
        var other = Assert.NotNull((await ready.StandingOfAsync(ready.Other)).DivergenceId);

        Assert.Equal(ResolutionOutcome.Resolved, await ready.DecideAsync(divergence, ResolutionMotive.TaxonomyReason, reason: "contexto-insuficiente"));
        Assert.Equal(ResolutionOutcome.Resolved, await ready.DecideAsync(other, ResolutionMotive.NeitherFits));
        var queued = await ready.QueueAsync(ready.World.Arbiter);

        Assert.Empty(queued.Open);
        Assert.Equal([new UndecidableCount(1, null, 1), new UndecidableCount(1, "contexto-insuficiente", 1)], queued.Undecidable);
    }

    [DatabaseFact]
    public async Task WhoDoesNotArbitrateInTheDomainIsToldNothing()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (_, _, divergence) = await ready.DivergeAsync();

        var queued = await ready.QueueAsync(ready.World.Curator);
        var elsewhere = await ready.QueueAsync(ready.World.Arbiter, domain: 2);

        Assert.Empty(queued.Open);
        Assert.Empty(elsewhere.Open);
        Assert.Null(await ready.Divergences.ReadAsync(1, divergence, ready.World.Curator, Token));
    }

    private static async Task<(long First, long Second, long Divergence)> DivergeWithSupportAsync(DivergenceCase ready)
    {
        var first = await SupportedAsync(ready, ready.World.First, DivergenceCase.CategoryA, (0, 6), (7, 10));
        var second = await SupportedAsync(ready, ready.World.Second, DivergenceCase.CategoryB, (0, 6));
        return (first, second, Assert.NotNull((await ready.StandingOfAsync(ready.Item)).DivergenceId));
    }

    private static async Task<long> SupportedAsync(DivergenceCase ready, long person, string category, params (int Start, int End)[] spans)
    {
        var clearance = Assert.NotNull(
            await new Annotations(ready.World.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(person, 1, ready.Item, Token));
        var support = AnnotationSupport.LinesOf(spans.Select((span, at) => new AnnotationSupport(ready.Item, at + 1, span.Start, span.End, clearance)));
        return Assert.NotNull((await CampaignCase.RecordAsync(ready.World, SeededAnnotations.Row(1, person, ready.Item, category) with { Support = support })).Id);
    }

    private static async Task<ResolutionOutcome> EmptiedAsync(DivergenceCase ready)
    {
        await ready.EmptyAsync();
        return ResolutionOutcome.NotFound;
    }

    /// <summary>Gives the arbitration to the two people who read the item.</summary>
    private static Task PromoteAsync(DivergenceCase ready) => ready.World.Content.Database.RunAsOwnerAsync(
        [Text($"UPDATE public.person SET function_name = 'Arbitragem' WHERE id IN ({ready.World.First}, {ready.World.Second})"), .. SeededGrants.FollowingTheRegistry]);

    private static string Counting(long divergence) => Text($"SELECT count(*) FROM public.arbitration_readings({divergence})");

    private static string Resolving(long divergence, long chosen, long refused, long person) => Text(
        $"INSERT INTO content.resolution (domain_id, divergence_id, chosen_annotation_id, refused_annotation_id, motive, arbitrated_by) VALUES (1, {divergence}, {chosen}, {refused}, 'other', {person})");

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
