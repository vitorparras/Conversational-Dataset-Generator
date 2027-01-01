using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Content.Dating;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Ingestion;
using Core.Persistence.Settings;
using Core.Persistence.Tests.Content;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// A database whose batches, reports, shift, items and configuration went through everything they may, by the flows of the system. In the first domain: an item emptied; three reports, one rejected, one
/// confirmed and one open; the shift of the dates; and after the seeded batch one open, one accepted by a review and one rejected by it. In the second: a batch rejected by the system. And a change of
/// configuration, of no domain.
/// </summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class RestoredBatchSource : IAsyncLifetime
{
    private const long Annotator = 1;
    private const long Curator = 3;

    private FidelityWorld? world;

    internal FidelityWorld World => world ?? throw new InvalidOperationException("The source was not started.");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        world = await FidelityWorld.CreateAsync();
        await world.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-curadora', 'Curadoria do acervo')", .. SeededGrants.FollowingTheRegistry]);
        var emptied = await world.Writer.AddPseudonymizedItemAsync(1, Text("esvaziado"), Token);
        await ReportAsync();
        var emptying = new ItemEmptying(ContentActor.Person(Curator), 1, emptied, EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(world.DataSource).EmptyAsync(emptying, Token)).Outcome);

        using (var custody = SyntheticCustody.Holding("deslocamento-datas/1/v1"))
        {
            _ = await new DateShifts(world.DataSource, custody.Content).EstablishAsync(ContentActor.Of(SystemWork.Taxonomy), 1, Token);
        }

        await CloseBatchesAsync();
        await SubmitAsync(world, Curator);
    }

    public async ValueTask DisposeAsync()
    {
        if (world is not null)
        {
            await world.DisposeAsync();
        }
    }

    /// <summary>Submits a change of configuration by the person.</summary>
    internal static async Task SubmitAsync(FidelityWorld world, long person)
    {
        var submission = new ConfigurationSubmission { Key = "Passwords:WorkFactor", Value = "12", Motive = "operational_adjustment", AuthorId = person };
        Assert.NotNull((await new ConfigurationChanges(world.DataSource).SubmitAsync(submission, Token)).ChangeId);
    }

    private static NewItemText Text(string word) => ItemTexts.PseudonymizedItem($"texto bruto {word} zqx", $"texto sanitizado {word} zqx", $"texto pseudonimizado {word} zqx");

    private async Task ReportAsync()
    {
        var reports = new PersonalDataReports(World.DataSource, TimeProvider.System);
        long[] items = [await AddAsync("um"), await AddAsync("dois"), await AddAsync("tres")];
        await World.AssignAsync(1);
        foreach (var item in items)
        {
            var clearance = Assert.NotNull(await new Annotations(World.DataSource, TimeProvider.System, SeededAnnotations.Alike).ClearanceOfAsync(Annotator, 1, item, Token));
            Assert.Equal(ReportOutcome.Recorded, await reports.RecordAsync(new(Annotator, 1, [new AnnotationSupport(item, 1, 0, 5, clearance)], ReportMotive.Name), Token));
        }

        Assert.Equal(ReportDecisionOutcome.Decided, await reports.RejectAsync(Curator, 1, 1, Token));
        var replacement = new PseudonymizedReplacement(World.DataSource, World.Content, text => [.. text.EnumerateRunes().Select(point => point.ToString())], (_, span) => span);
        var marker = PseudonymizedTexts.Draw(1)[0];
        var confirmed = new ItemDecision(Curator, 1, items[1], [new SpanDecision([2], () => marker)]);
        Assert.Equal(ItemDecisionOutcome.Decided, await new ItemReports(World.DataSource, TimeProvider.System).DecideAsync(replacement, confirmed, Token));
    }

    private Task<long> AddAsync(string word) => World.Writer.AddPseudonymizedItemAsync(1, Text(word), Token);

    private async Task CloseBatchesAsync()
    {
        await World.LeaveABatchOpenAsync();

        var accepted = await DrawnAsync(async batch => (await World.RealWriter.AddPseudonymizedItemAsync(1, batch, Text("aceito"), Token)).ItemId);
        Assert.Equal(BatchReviewOutcome.Marked, (await new SampleMarks(World.DataSource).MarkAsync(new BatchMarking(1, accepted, Annotator, 1), Token)).Outcome);
        Assert.Equal(BatchReviewOutcome.Approved, (await new BatchApprovals(World.DataSource).ApproveAsync(new BatchApproval(1, accepted, Annotator), Token)).Outcome);

        var refused = await DrawnAsync(async batch => await World.RealWriter.AddItemTextAsync(1, batch, ItemTexts.Of("texto bruto recusado zqx", "texto sanitizado recusado zqx"), Token));
        Assert.Equal(BatchReviewOutcome.Rejected, (await new SampleRefusals(World.DataSource).RefuseAsync(new BatchRefusing(1, refused, Annotator, 1), Token)).Outcome);

        var batches = new IngestionBatches(World.DataSource, TestConditions.Known);
        var submission = new SubmissionOpening(new SubmissionReceipt(new string('a', 32), 10, new string('a', 64)), OriginDeclaration.Unknown);
        var interrupted = Assert.NotNull((await batches.OpenAsync(new BatchOpening(2, Annotator, null, submission), Token)).BatchId);
        var rejected = await batches.RejectAsync(new BatchClosing(2, interrupted, CustodyAuthor.System) { Submitter = Annotator }, BatchMotives.SubmissionInterrupted, Token);
        Assert.Equal(BatchOutcome.Rejected, rejected.Outcome);
    }

    // A batch of the item written, drawn for the review.
    private async Task<long> DrawnAsync(Func<long, Task<long?>> write)
    {
        var opened = await new IngestionBatches(World.DataSource, TestConditions.Known).OpenAsync(new BatchOpening(1, Annotator), Token);
        var batch = Assert.NotNull(opened.BatchId);
        _ = Assert.NotNull(await write(batch));
        Assert.Equal(BatchReviewOutcome.Drawn, (await new BatchReviews(World.DataSource, 3).DrawAsync(new BatchSampling(1, batch, Annotator), Token)).Outcome);
        return batch;
    }
}
