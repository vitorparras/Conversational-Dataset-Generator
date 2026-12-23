using System.Data;
using System.Globalization;
using Core.Agreement;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>The second independent reading that differs opens the divergence of the item, and only a third person resolves it, with the two readings as they were.</summary>
[Trait("Category", "Database")]
public sealed class DivergenceTests
{
    private const string Annotations = "SELECT string_agg(to_jsonb(n)::text, E'\\n' ORDER BY id) FROM content.annotation n";
    private const string Opened = "SELECT string_agg(concat_ws('|', item_id, first_annotation_id, second_annotation_id, differs), ',' ORDER BY id) FROM content.divergence";
    private const string Resolved = "SELECT string_agg(concat_ws('|', divergence_id, chosen_annotation_id, refused_annotation_id, motive, undecided_reason, arbitrated_by), ',' ORDER BY id) FROM content.resolution";

    private const string Events =
        "SELECT concat_ws('|', item_id, step, reason, reference, coalesce(actor_person_id::text, 'system')) FROM public.custody_event WHERE item_kind = 'divergence' ORDER BY sequence";

    private const string HeldEvent = "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'person', 1, 'person_created', 'administrative_act')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ThirdPersonResolvesAndBothReadingsStay()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, second, divergence) = await ready.DivergeAsync();
        var before = await ready.SeenAsync(Annotations);

        var outcome = await ready.ResolveAsync(divergence, ResolutionMotive.OtherDoesNotFit, chosen: second);

        Assert.Equal(ResolutionOutcome.Resolved, outcome);
        Assert.Equal(before, await ready.SeenAsync(Annotations));
        Assert.Equal(Text($"{ready.Item}|{first}|{second}|categories"), await ready.SeenAsync(Opened));
        Assert.Equal(Text($"{divergence}|{second}|{first}|other_does_not_fit|{ready.World.Arbiter}"), await ready.SeenAsync(Resolved));
        Assert.Equal(new DivergenceCase.Standing(ready.Item, divergence, Chose: true, Read: true, Decided: true), await ready.StandingOfAsync(ready.Item));
        Assert.Equal(
            [Text($"{divergence}|divergence_opened|administrative_act|system"), Text($"{divergence}|divergence_resolved|administrative_act|{ready.World.Arbiter}")],
            await ready.World.Content.Database.FirstColumnAsOwnerAsync(Events));
    }

    [DatabaseFact]
    public async Task AuthorOfAReadingIsRefusedByTheDatabase()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, second, divergence) = await ready.DivergeAsync();
        await ready.World.Content.Database.RunAsOwnerAsync(
            [Text($"UPDATE public.person SET function_name = 'Arbitragem' WHERE id IN ({ready.World.First}, {ready.World.Second})"), .. SeededGrants.FollowingTheRegistry]);

        var refusals = new[]
        {
            await ready.World.RefusalAsync(ContentActor.Person(ready.World.First), Resolving(divergence, (second, first), ready.World.First)),
            await ready.World.RefusalAsync(ContentActor.Person(ready.World.Second), Resolving(divergence, (first, second), ready.World.Second)),
        };

        Assert.Equal(["CE007:resolution_not_by_an_author", "CE007:resolution_not_by_an_author"], refusals);
        Assert.Equal(ResolutionOutcome.AuthorOfAReading, await ready.ResolveAsync(divergence, ResolutionMotive.Other, first, person: ready.World.First));
        Assert.Null((await ready.StandingOfAsync(ready.Item)).Chose);
    }

    [DatabaseFact]
    public async Task MeasureIsTheSameBeforeAndAfterTheResolution()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await ready.DivergeAsync();
        _ = await ready.ReadAsync(ready.Other, ready.World.First);
        _ = await ready.ReadAsync(ready.Other, ready.World.Second);
        var before = await ready.MeasuredAsync();

        Assert.Equal(ResolutionOutcome.Resolved, await ready.ResolveAsync(divergence, ResolutionMotive.DefinitionAmbiguous, first));
        var after = await ready.MeasuredAsync();

        Assert.Equal(2, ObservedAgreementMeasure.Of(before, ReplicatedCounting.Every).Total.Items);
        Assert.Equal(Measures(before), Measures(after));
    }

    [DatabaseFact]
    public async Task OpenDivergenceIsNeitherClosedNorAgreed()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await ready.DivergeAsync();
        _ = await ready.ReadAsync(ready.Other, ready.World.First);
        _ = await ready.ReadAsync(ready.Other, ready.World.Second);

        var standings = await ready.StandingsAsync();
        var open = (await ready.LatestAsync()).Progress;
        Assert.Equal(ResolutionOutcome.Resolved, await ready.ResolveAsync(divergence, ResolutionMotive.Other, first));
        var closed = (await ready.LatestAsync()).Progress;

        Assert.Equal([new(ready.Item, divergence, Chose: null, Read: true, Decided: true), new(ready.Other, null, Chose: null, Read: true, Decided: true)], standings);
        Assert.Equal((2, 1, 1, 0), (open.Items, open.Decided, open.InDivergence, open.Lacking));
        Assert.Equal((2, 2, 0, 0), (closed.Items, closed.Decided, closed.InDivergence, closed.Lacking));
    }

    [DatabaseFact]
    public async Task DivergenceOfAnItemAThirdPersonHasYetToReadIsCountedAsOpen()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        await ready.GiveToAThirdPersonAsync();
        _ = await ready.DivergeAsync();

        var progress = (await ready.LatestAsync()).Progress;

        Assert.Equal((3, 0, 1, 3), (progress.Items, progress.Decided, progress.InDivergence, progress.Lacking));
    }

    [DatabaseFact]
    public async Task TwoReadingsAtOnceOpenOneDivergence()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        Task<long> first;
        Task<long> second;
        await using (var holding = await ContentTransaction.BeginAsync(ready.World.Content.DataSource, ready.World.Content.Actor, 1, IsolationLevel.Serializable, Token))
        {
            await using var held = holding.CreateCommand(HeldEvent);
            _ = await held.ExecuteNonQueryAsync(Token);
            first = ready.ReadAsync(ready.Item, ready.World.First);
            second = ready.ReadAsync(ready.Item, ready.World.Second, DivergenceCase.CategoryB);
            await Contention.UntilSomeoneWaitsAsync(ready.World.Content, sessions: 2, first, second);
            await holding.CommitAsync(Token);
        }

        var written = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Equal(Text($"{ready.Item}|{written.Min()}|{written.Max()}|categories"), await ready.SeenAsync(Opened));
        _ = Assert.Single(await ready.World.Content.Database.FirstColumnAsOwnerAsync(Events));
    }

    [DatabaseFact]
    public async Task ReadingWhoseDivergenceMeetsAnotherEventOfTheChainIsWrittenAgain()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var first = await ready.ReadAsync(ready.Item, ready.World.First);
        Task<long> second;
        await using (var holding = await ContentTransaction.BeginAsync(ready.World.Content.DataSource, ready.World.Content.Actor, 1, IsolationLevel.Serializable, Token))
        {
            await using var held = holding.CreateCommand(HeldEvent);
            _ = await held.ExecuteNonQueryAsync(Token);
            second = ready.ReadAsync(ready.Item, ready.World.Second, DivergenceCase.CategoryB);
            await Contention.UntilSomeoneWaitsAsync(ready.World.Content, writing: second);
            await holding.CommitAsync(Token);
        }

        var written = await second.WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Equal(Text($"{ready.Item}|{first}|{written}|categories"), await ready.SeenAsync(Opened));
        _ = Assert.Single(await ready.World.Content.Database.FirstColumnAsOwnerAsync(Events));
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosingWithADivergenceOpenStaysWrittenWhateverComesLater(bool resolves)
    {
        await using var ready = await DivergenceCase.CreateAsync(CampaignStop.AllDecided);
        var (first, _, divergence) = await ready.DivergeAsync();
        _ = await ready.ReadAsync(ready.Other, ready.World.First);
        _ = await ready.ReadAsync(ready.Other, ready.World.Second);
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync());

        if (resolves)
        {
            Assert.Equal(ResolutionOutcome.Resolved, await ready.ResolveAsync(divergence, ResolutionMotive.Other, first));
        }
        else
        {
            await ready.EmptyAsync();
        }

        var closed = await ready.LatestAsync();
        Assert.Equal((0, true, 0), (closed.LackedAtClosing, closed.DivergedAtClosing, closed.Progress.InDivergence));
        Assert.False(closed.ReachedStop(DateTimeOffset.UtcNow));
    }

    [DatabaseTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DivergenceSettledBeforeTheClosingDoesNotKeepTheStopFromBeingReached(bool resolves)
    {
        await using var ready = await DivergenceCase.CreateAsync(CampaignStop.AllDecided);
        var (first, _, divergence) = await ready.DivergeAsync();
        _ = await ready.ReadAsync(ready.Other, ready.World.First);
        _ = await ready.ReadAsync(ready.Other, ready.World.Second);
        if (resolves)
        {
            Assert.Equal(ResolutionOutcome.Resolved, await ready.ResolveAsync(divergence, ResolutionMotive.Other, first));
        }
        else
        {
            await ready.EmptyAsync();
        }

        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync());

        var closed = await ready.LatestAsync();
        Assert.Equal((0, false), (closed.LackedAtClosing, closed.DivergedAtClosing));
        Assert.True(closed.ReachedStop(DateTimeOffset.UtcNow));
    }

    [DatabaseFact]
    public async Task EmptiedItemLeavesTheQueue()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await ready.DivergeAsync();

        await ready.EmptyAsync();

        Assert.Equal([ready.Other], (await ready.StandingsAsync()).Select(standing => standing.ItemId));
        Assert.Equal(ResolutionOutcome.NotFound, await ready.ResolveAsync(divergence, ResolutionMotive.Other, first));
    }

    [DatabaseFact]
    public async Task ReadingsThatDifferOnlyInWhatWasNotDeclaredOpenNothing()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var both = SeededAnnotations.Row(1, ready.World.First, ready.Item) with { Categories = "zqx-cat-a\nzqx-cat-b" };

        Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, both)).Outcome);
        Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, both with { AuthorId = ready.World.Second, Principal = DivergenceCase.CategoryB })).Outcome);

        Assert.Equal(new DivergenceCase.Standing(ready.Item, null, Chose: null, Read: true, Decided: true), await ready.StandingOfAsync(ready.Item));
    }

    [DatabaseFact]
    public async Task CorrectionNeitherOpensNorUndoesADivergence()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (_, second, divergence) = await ready.DivergeAsync();

        var corrected = await CampaignCase.RecordAsync(ready.World, SeededAnnotations.Row(1, ready.World.Second, ready.Item) with { Corrects = second });

        Assert.Equal(AnnotationOutcome.Recorded, corrected.Outcome);
        Assert.Equal(new DivergenceCase.Standing(ready.Item, divergence, Chose: null, Read: true, Decided: true), await ready.StandingOfAsync(ready.Item));
    }

    [DatabaseFact]
    public async Task UndecidableTakesAReasonOfTheVersionOrThatNeitherFits()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await ready.DivergeAsync();

        var refused = new[]
        {
            await ready.ResolveAsync(divergence, ResolutionMotive.TaxonomyReason, reason: "zqx-motivo-alheio"),
            await ready.ResolveAsync(divergence, ResolutionMotive.TaxonomyReason),
            await ready.ResolveAsync(divergence, ResolutionMotive.NeitherFits, reason: "contexto-insuficiente"),
            await ready.ResolveAsync(divergence, ResolutionMotive.NeitherFits, chosen: first),
            await ready.ResolveAsync(divergence, ResolutionMotive.Other),
        };
        var resolved = await ready.ResolveAsync(divergence, ResolutionMotive.TaxonomyReason, reason: "contexto-insuficiente");

        Assert.All(refused, outcome => Assert.Equal(ResolutionOutcome.MotiveNotListed, outcome));
        Assert.Equal(ResolutionOutcome.Resolved, resolved);
        Assert.Equal(Text($"{divergence}|taxonomy_reason|contexto-insuficiente|{ready.World.Arbiter}"), await ready.SeenAsync(Resolved));
        Assert.False((await ready.StandingOfAsync(ready.Item)).Chose);
    }

    [DatabaseTheory]
    [InlineData(ResolutionMotive.OtherDoesNotFit, true, "other_does_not_fit")]
    [InlineData(ResolutionMotive.DefinitionAmbiguous, true, "definition_ambiguous")]
    [InlineData(ResolutionMotive.OtherLackedContext, true, "other_lacked_context")]
    [InlineData(ResolutionMotive.Other, true, "other")]
    [InlineData(ResolutionMotive.NeitherFits, false, "neither_fits")]
    public async Task EachMotiveIsKeptByItsCode(ResolutionMotive motive, bool chooses, string code)
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await ready.DivergeAsync();

        var outcome = await ready.ResolveAsync(divergence, motive, chooses ? first : null);

        Assert.Equal(ResolutionOutcome.Resolved, outcome);
        Assert.Equal(code, await ready.SeenAsync("SELECT motive FROM content.resolution"));
    }

    [DatabaseFact]
    public async Task OnlyWhoArbitratesResolvesAndOnlyOnce()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, second, divergence) = await ready.DivergeAsync();
        var elsewhere = await ready.ReadAsync(ready.Other, ready.World.First);

        var outcomes = new[]
        {
            await ready.ResolveAsync(divergence, ResolutionMotive.Other, first, person: ready.World.Curator),
            await ready.ResolveAsync(divergence + 1, ResolutionMotive.Other, first),
            await ready.ResolveAsync(divergence, ResolutionMotive.Other, elsewhere),
            await ready.ResolveAsync(divergence, ResolutionMotive.Other, first),
            await ready.ResolveAsync(divergence, ResolutionMotive.Other, second),
        };

        Assert.Equal(
            [ResolutionOutcome.NotArbitrator, ResolutionOutcome.NotFound, ResolutionOutcome.NotFound, ResolutionOutcome.Resolved, ResolutionOutcome.AlreadyResolved], outcomes);
    }

    [DatabaseFact]
    public async Task TwoResolutionsAtOnceKeepOne()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, second, divergence) = await ready.DivergeAsync();
        Task<ResolutionOutcome> one;
        Task<ResolutionOutcome> other;
        await using (var holding = await ContentTransaction.BeginAsync(ready.World.Content.DataSource, ready.World.Content.Actor, 1, IsolationLevel.Serializable, Token))
        {
            await using var held = holding.CreateCommand(HeldEvent);
            _ = await held.ExecuteNonQueryAsync(Token);
            one = ready.ResolveAsync(divergence, ResolutionMotive.Other, first);
            other = ready.ResolveAsync(divergence, ResolutionMotive.Other, second);
            await Contention.UntilSomeoneWaitsAsync(ready.World.Content, sessions: 2, one, other);
            await holding.CommitAsync(Token);
        }

        var outcomes = await Task.WhenAll(one, other).WaitAsync(TimeSpan.FromSeconds(30), Token);

        Assert.Equal([ResolutionOutcome.Resolved, ResolutionOutcome.AlreadyResolved], outcomes.Order());
        Assert.Equal(1L, await ready.World.AsAsync(ContentActor.Of(SystemWork.Assignment), "SELECT count(*) FROM content.resolution"));
    }

    private static string Resolving(long divergence, (long Chosen, long Refused) readings, long person) => Text(
        $"INSERT INTO content.resolution (domain_id, divergence_id, chosen_annotation_id, refused_annotation_id, motive, arbitrated_by) VALUES (1, {divergence}, {readings.Chosen}, {readings.Refused}, 'other', {person})");

    // Every value of the three measures, compared as the exact quotient it is.
    private static object?[] Measures(IReadOnlyList<ItemReading> readings)
    {
        var alpha = AlphaMeasure.Of(readings, ReplicatedCounting.Every);
        var kappa = Assert.Single(KappaMeasure.OfEachPair(readings, ReplicatedCounting.Every));
        return [ObservedAgreementMeasure.Of(readings, ReplicatedCounting.Every), kappa.Observed, kappa.Chance, kappa.Value, alpha.Uniform, alpha.Overlap];
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
