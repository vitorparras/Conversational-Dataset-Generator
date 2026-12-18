using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What was annotated in a trial or in a campaign that ended is not rewritten by the one open: a correction stays in its campaign, and so does a form opened in another.</summary>
[Trait("Category", "Database")]
public sealed class CampaignCorrectionTests
{
    /// <summary>Makes the one annotation there is one of a trial, from before any campaign, which only the superuser can with the guards of the table set aside.</summary>
    private const string ToTrial =
        "ALTER TABLE content.annotation DISABLE TRIGGER USER; UPDATE content.annotation SET campaign_id = NULL, recorded_at = '2026-01-01T00:00:00Z'; ALTER TABLE content.annotation ENABLE TRIGGER USER";

    [DatabaseFact]
    public async Task CorrectionStaysInItsCampaign()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var first = await ready.OpenedAsync();
        var row = SeededAnnotations.Row(1, ready.World.First, ready.Comments[0]);
        var ended = Assert.NotNull((await CampaignCase.RecordAsync(ready.World, row)).Id);
        await NextAsync(ready, first.Id);
        _ = await ready.World.AssignAsync(ready.Comments[0], ready.World.First);

        var ofEnded = await CampaignCase.RecordAsync(ready.World, row with { Corrects = ended });
        _ = await ready.World.Content.AsSuperuserAsync(ToTrial);
        var ofTrial = await CampaignCase.RecordAsync(ready.World, row with { Corrects = ended });
        var again = await CampaignCase.RecordAsync(ready.World, row);
        var ofItsOwn = await CampaignCase.RecordAsync(ready.World, row with { Corrects = again.Id });

        Assert.Equal((AnnotationOutcome.CorrectedNotFound, AnnotationOutcome.CorrectedNotFound), (ofEnded.Outcome, ofTrial.Outcome));
        Assert.Equal((AnnotationOutcome.Recorded, AnnotationOutcome.Recorded), (again.Outcome, ofItsOwn.Outcome));
    }

    [DatabaseFact]
    public async Task FormOpenedInAnotherCampaignRecordsNothing()
    {
        await using var ready = await CampaignCase.CreateAsync();
        var first = await ready.OpenedAsync();
        var marked = await SeededAnnotations.InOpenCampaignAsync(ready.World.Content.DataSource, SeededAnnotations.Row(1, ready.World.First, ready.Comments[0]));
        await NextAsync(ready, first.Id);

        var refused = await new Annotations(ready.World.Content.DataSource, TimeProvider.System).RecordAsync(marked, TestContext.Current.CancellationToken);

        Assert.Equal(AnnotationOutcome.OtherCampaign, refused.Outcome);
        Assert.Equal(0L, await ready.World.AsAsync(ContentActor.Of(SystemWork.GuaranteeCheck), "SELECT count(*) FROM content.annotation"));
    }

    private static async Task NextAsync(CampaignCase ready, long open)
    {
        Assert.Equal(CampaignOutcome.Done, await ready.CloseAsync(open));
        Assert.Equal(CampaignOutcome.Done, (await ready.OpenAsync(ready.Declared with { PairPercent = 0 })).Outcome);
    }
}
