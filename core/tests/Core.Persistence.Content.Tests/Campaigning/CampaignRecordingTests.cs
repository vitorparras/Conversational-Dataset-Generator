using System.Data;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>An annotation is recorded while a campaign is open, by a person of it and on an item of it, and leads to what was declared; a labelled sequence is annotated only on a span.</summary>
[Trait("Category", "Database")]
public sealed class CampaignRecordingTests
{
    private const string Recorded = "SELECT count(*) FROM content.annotation";

    private const string HeldEvent =
        "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'person', 1, 'person_created', 'administrative_act')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RecordingWithoutOpenCampaignIsRefused()
    {
        await using var ready = await CampaignCase.CreateAsync();

        var never = await CampaignCase.RecordAsync(ready.World, SeededAnnotations.Row(1, ready.World.First, ready.Comments[0]));
        _ = await ready.CloseAsync((await ready.OpenedAsync()).Id);
        var closed = await CampaignCase.RecordAsync(ready.World, SeededAnnotations.Row(1, ready.World.First, ready.Comments[0]));

        // Nothing is of anyone before the first campaign; what the closed one gave is still the person's, and no longer annotated.
        Assert.Equal((AnnotationOutcome.ItemNotFound, AnnotationOutcome.NoOpenCampaign), (never.Outcome, closed.Outcome));
        Assert.Equal(0L, await CountAsync(ready.World));
        Assert.Empty(await ready.World.Content.Database.FirstColumnAsOwnerAsync("SELECT sequence::text FROM public.custody_event WHERE step = 'annotation_recorded'"));
    }

    [DatabaseFact]
    public async Task AnnotationLeadsToItsDeclaration()
    {
        await using var ready = await CampaignCase.CreateAsync();
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { RepeatPercent = 5 })).Outcome);
        var opened = await ready.LatestAsync();

        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(ready.World, ready.Comments[0], ready.World.First));

        Assert.Equal(
            $"{opened.Id}|ensaio-1|comment|100|5|7|true|false|true|0|jaccard|nominal|third_person_one_reading_or_undecidable_with_reason|false|2031-03-04|70|{ready.World.Curator}",
            await ready.World.Content.InDomainAsync(
                1,
                "SELECT concat_ws('|', c.id, c.taxonomy_version, c.form, c.pair_percent, c.repeat_percent, c.repeat_days, c.counts_categories::text, c.counts_principal::text, "
                + "c.counts_axes::text, c.boundary_tolerance, c.credit, c.distance, c.arbitration, c.suggestion::text, c.stop_on, c.floor_percent, c.opened_by) "
                + "FROM content.annotation n JOIN content.campaign c ON c.id = n.campaign_id AND c.taxonomy_version = n.taxonomy_version"));
    }

    [DatabaseTheory]
    [InlineData(null, 0)]
    [InlineData(0, 0)]
    [InlineData(365, 365)]
    public async Task CampaignWhereNothingGoesBackKeepsTheDaysAsTyped(int? typed, int kept)
    {
        await using var ready = await CampaignCase.CreateAsync();

        var opened = await ready.OpenAsync(ready.Declared with { RepeatPercent = 0, RepeatDays = typed });

        Assert.Equal(CampaignOutcome.Done, opened.Outcome);
        Assert.Equal(kept, (await ready.LatestAsync()).Declared.RepeatDays);
    }

    [DatabaseFact]
    public async Task RecordingOutsideTheCampaignIsRefused()
    {
        await using var ready = await CampaignCase.CreateAsync();
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { People = [ready.World.First], PairPercent = 0 })).Outcome);

        var anotherItem = await CampaignCase.RecordAsync(ready.World, SeededAnnotations.Row(1, ready.World.First, ready.Document));
        var anotherPerson = await CampaignCase.RecordAsync(ready.World, SeededAnnotations.Row(1, ready.World.Second, ready.Comments[0]));

        var (conversation, parts) = await ready.World.MaterialAsync("conversation", 1, covered: false);
        var whole = SeededAnnotations.Row(1, ready.World.First, item: null) with { BatchId = conversation };
        var anotherMaterial = await CampaignCase.RecordAsync(ready.World, whole);

        Assert.Equal((AnnotationOutcome.ItemNotFound, AnnotationOutcome.ItemNotFound), (anotherItem.Outcome, anotherPerson.Outcome));
        Assert.Equal(AnnotationOutcome.ItemNotFound, anotherMaterial.Outcome);
        Assert.Equal(0L, await CountAsync(ready.World));

        // The same material is recorded once the campaign has its item and gives it to the person.
        await SeededCampaigns.CoverAsync(ready.World.Content.Database.AppConnectionString, 1);
        _ = await ready.World.AssignAsync(parts[0], ready.World.First);
        Assert.Equal(AnnotationOutcome.Recorded, (await SeededAnnotations.TryRecordAsync(ready.World.Content.DataSource, whole)).Outcome);
    }

    /// <summary>Both begin while the chain is held: whichever commits first, what is written as lacking is what the annotations of the closed campaign say.</summary>
    [DatabaseFact]
    public async Task ClosingThatCrossesARecordingCountsIt()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var opened = await ready.OpenedAsync();
        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(ready.World, ready.Comments[0], ready.World.Second));
        var marked = await SeededAnnotations.InOpenCampaignAsync(ready.World.Content.DataSource, SeededAnnotations.Row(1, ready.World.First, ready.Comments[0]));
        Task<AnnotationResult> recording;
        Task<CampaignOutcome> closing;
        await using (var holding = await ContentTransaction.BeginAsync(ready.World.Content.DataSource, ready.World.Content.Actor, 1, IsolationLevel.Serializable, Token))
        {
            await using var held = holding.CreateCommand(HeldEvent);
            _ = await held.ExecuteNonQueryAsync(Token);
            recording = new Annotations(ready.World.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike).RecordAsync(marked, Token);
            await Contention.UntilSomeoneWaitsAsync(ready.World.Content, writing: recording);
            closing = ready.CloseAsync(opened.Id);
            await Contention.UntilSomeoneWaitsAsync(ready.World.Content, sessions: 2, recording, closing);
            await holding.CommitAsync(Token);
        }

        var recorded = (await recording.WaitAsync(TimeSpan.FromSeconds(30), Token)).Outcome;
        Assert.Equal(CampaignOutcome.Done, await closing.WaitAsync(TimeSpan.FromSeconds(30), Token));
        var closed = await ready.LatestAsync();

        Assert.Contains(recorded, new[] { AnnotationOutcome.Recorded, AnnotationOutcome.NoOpenCampaign });
        Assert.Equal(closed.Progress.Lacking, closed.LackedAtClosing);
    }

    [DatabaseFact]
    public async Task RecordingThatCrossesTheClosingIsRefused()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var opened = await ready.OpenedAsync();
        var marked = await SeededAnnotations.InOpenCampaignAsync(ready.World.Content.DataSource, SeededAnnotations.Row(1, ready.World.First, ready.Comments[0]));
        await using var closing = await ContentTransaction.BeginAsync(ready.World.Content.DataSource, ContentActor.Person(ready.World.Curator), 1, Token);
        await using var closure = closing.CreateCommand(
            "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) VALUES (@curator, 'campaign', @campaign, 'campaign_closed', 'administrative_act'); "
            + "UPDATE content.campaign SET closed_by = @curator, lacking = 2 WHERE id = @campaign");
        _ = closure.Parameters.AddWithValue("curator", ready.World.Curator);
        _ = closure.Parameters.AddWithValue("campaign", opened.Id);
        _ = await closure.ExecuteNonQueryAsync(Token);

        var recording = new Annotations(ready.World.Content.DataSource, TimeProvider.System, SeededAnnotations.Alike).RecordAsync(marked, Token);
        await Contention.UntilSomeoneWaitsAsync(ready.World.Content, writing: recording);
        await closing.CommitAsync(Token);

        Assert.Equal(AnnotationOutcome.NoOpenCampaign, (await recording.WaitAsync(TimeSpan.FromSeconds(30), Token)).Outcome);
        Assert.Equal(0L, await CountAsync(ready.World));
    }

    [DatabaseFact]
    public async Task LabelledSequenceWithoutASpanIsRefused()
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync("labeled_sequence", 1);

        Assert.Equal(AnnotationOutcome.SpanRequired, await CampaignCase.AnnotateAsync(world, items[0], world.First));
        Assert.Equal(0L, await CountAsync(world));
    }

    [DatabaseTheory]
    [InlineData("conversation")]
    [InlineData("comment")]
    [InlineData("document")]
    public async Task OtherFormsStillRecordOnTheItem(string form)
    {
        await using var world = await AssignmentWorld.CreateAsync();
        var (_, items) = await world.MaterialAsync(form, 1);

        Assert.Equal(AnnotationOutcome.Recorded, await CampaignCase.AnnotateAsync(world, items[0], world.First));
        Assert.Equal(1L, await CountAsync(world));
    }

    private static Task<object?> CountAsync(AssignmentWorld world) => world.AsAsync(ContentActor.Of(SystemWork.GuaranteeCheck), Recorded);
}
