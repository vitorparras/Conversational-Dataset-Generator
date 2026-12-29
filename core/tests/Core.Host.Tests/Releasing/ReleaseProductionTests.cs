using System.Text;
using System.Text.Json;
using Core.Boundary.Http;
using Core.Export;
using Core.Export.Auditing;
using Core.Export.Writing;
using Core.Host.Releasing;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Contracts.Residue;
using Core.Persistence.Content;
using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Releasing;

/// <summary>
/// The production of an export over an approved request: it is made only with a seal sent at once, the set as it was approved and files where nothing is found; it stops at the first check that
/// fails and says which; what may pass leaves it open, to be made again from the start; and nothing of the material is told.
/// </summary>
[Trait("Category", "Database")]
public sealed class ReleaseProductionTests
{
    private const string Planted = "zqx 000.000.000-01";

    private const string BreakTheMaps =
        "ALTER TABLE content.reversal_map DISABLE TRIGGER USER; "
        + "UPDATE content.reversal_map SET entries = set_byte(entries, length(entries) - 1, get_byte(entries, length(entries) - 1) # 255); "
        + "ALTER TABLE content.reversal_map ENABLE TRIGGER USER";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ApprovedRequestIsProducedWithTheSealSentAtOnce()
    {
        await using var world = await ProductionWorld.SentAsync();
        var progress = new ReleaseProgress();

        var made = await world.MakeAsync(progress: progress);
        var none = await world.MakeAsync(progress: progress);

        Assert.Equal((true, null, "ready:made", 1), (made, none, await world.StatesAsync(), world.Sent.Count));
        Assert.Equal(3, (await world.NoteAsync(progress))!.Unanswered);
        Assert.All(world.Log.Lines, line => Assert.DoesNotContain("zqx", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task DigestOfTheFilesIsTheOneTheChainKeeps()
    {
        await using var world = await ProductionWorld.SentAsync();
        _ = await world.MakeAsync();

        var files = await FilesOfAsync(world);
        var kept = await world.Release.Inner.ScalarAsync("SELECT substring(reference from 'conteudo=([0-9a-f]{64})') FROM public.custody_event WHERE step = 'export_produced'");

        Assert.Equal(DatasetArchive.DigestOf(DatasetArchive.SumsOf(files)), kept);
    }

    [DatabaseFact]
    public async Task SealThatIsNotSentProducesNothingEvenWithOneAccepted()
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.SealAsync(CustodyAuthor.System);
        world.Answer = new SealDeliveryResult(SealDeliveryFailure.DestinationAnswered, 500);
        var progress = new ReleaseProgress();

        var made = await world.MakeAsync(progress: progress);

        var note = await world.NoteAsync(progress);
        Assert.Equal((true, "blocked:2"), (made, await world.StatesAsync()));
        Assert.Equal((ExportRunCheck.Seal, true), (note!.At, note.IsUnsealed));
    }

    [DatabaseFact]
    public async Task SealOnTheSameMachineIsRefused()
    {
        await using var world = await ProductionWorld.SentAsync();
        var sealer = new ChainSealer(world.Release.Inner.Submissions.DataSource, TimeProvider.System);
        _ = await sealer.RecordAsync(CustodyAuthor.System, Token);
        var progress = new ReleaseProgress();

        var made = await world.MakeAsync(isManual: true, progress);

        var note = await world.NoteAsync(progress);
        Assert.Equal((true, "blocked:2"), (made, await world.StatesAsync()));
        Assert.Equal((ExportRunCheck.Seal, false), (note!.At, note.IsUnsealed));
    }

    [DatabaseFact]
    public async Task SealAPersonKeptIsEnoughWhenNoneIsSent()
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.SealAsync(CustodyAuthor.Person(world.Release.Inner.Curator));

        var made = await world.MakeAsync(isManual: true);

        Assert.Equal((true, "ready:made", 0), (made, await world.StatesAsync(), world.Sent.Count));
    }

    [DatabaseFact]
    public async Task PlantedResidueProducesNothing()
    {
        await using var world = await ProductionWorld.SentAsync(Planted);

        _ = await world.MakeAsync();

        Assert.Equal("blocked:10", await world.StatesAsync());
        Assert.Equal("true", await world.Release.Inner.ScalarAsync(
            "SELECT string_agg((kind = 'document' AND item_id = (SELECT min(item_id) FROM content.campaign_item))::text, ',') FROM content.export_finding"));
        Assert.All(world.Log.Lines, line => Assert.DoesNotContain("000.000", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task RepeatedRunIsBlockedAgain()
    {
        await using var world = await ProductionWorld.SentAsync(Planted);

        _ = await world.MakeAsync();
        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();

        Assert.Equal("blocked:10,blocked:10", await world.StatesAsync());
    }

    [DatabaseFact]
    public async Task ResidueIsKeptByItsPlaceAndNeverByWhatIsWrittenThere()
    {
        await using var world = await ProductionWorld.SentAsync(Planted);

        _ = await world.MakeAsync();

        // The order of the items in the file is the one of their codes, which are drawn.
        var code = await world.Release.Inner.ScalarAsync("SELECT code FROM content.item_text WHERE id = (SELECT min(item_id) FROM content.campaign_item)");
        var lines = await ItemsOfAsync(world);
        var record = 1 + lines.FindIndex(line => line.GetProperty("codigo").GetString() == code);
        Assert.Equal("000.000.000-01", lines[record - 1].GetProperty("texto").GetString()![4..18]);
        Assert.Equal($"itens.jsonl:{record}:4:18:document:true", await world.Release.Inner.ScalarAsync(
            "SELECT string_agg(concat_ws(':', file, record, span_start, span_end, kind, (item_id = (SELECT min(item_id) FROM content.campaign_item))::text), ',') FROM content.export_finding"));
        Assert.Equal("0", await world.Release.Inner.ScalarAsync(
            $"SELECT count(*)::text FROM (SELECT to_jsonb(f)::text AS said FROM content.export_finding f UNION ALL SELECT to_jsonb(e)::text FROM public.custody_event e) s WHERE said LIKE '%000.000%' OR said LIKE '%{ReleasedStretch.DigestOf("000.000.000-01")}%'"));
    }

    [DatabaseFact]
    public async Task ReleasedResidueNoLongerStopsTheProduction()
    {
        await using var world = await ProductionWorld.SentAsync(Planted);
        _ = await world.MakeAsync();
        await world.ReleaseEveryFindingAsync();

        _ = await world.SendAgainAsync();
        var made = await world.MakeAsync();

        Assert.Equal((true, "blocked:10,ready:made"), (made, await world.StatesAsync()));
        Assert.All(world.Log.Lines, line => Assert.DoesNotContain("000.000", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task ReleaseGivenForOtherFilesDoesNotStand()
    {
        await using var world = await ProductionWorld.SentAsync(Planted);
        _ = await world.MakeAsync();
        await world.ReleaseEveryFindingAsync();
        await world.Release.Inner.Submissions.Database.ExecuteAsSuperuserAsync(
            "ALTER TABLE content.export_finding DISABLE TRIGGER USER; UPDATE content.export_finding SET files_digest = repeat('a', 64); ALTER TABLE content.export_finding ENABLE ALWAYS TRIGGER export_finding_is_released_once");

        _ = await world.SendAgainAsync();
        _ = await world.MakeAsync();

        Assert.Equal("blocked:10,blocked:10", await world.StatesAsync());
    }

    [DatabaseFact]
    public async Task MapThatDoesNotOpenProducesNothing()
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.Release.Inner.Submissions.Database.ExecuteAsSuperuserAsync(BreakTheMaps);
        var progress = new ReleaseProgress();

        _ = await world.MakeAsync(progress: progress);

        var note = await world.NoteAsync(progress);
        Assert.Equal("blocked:10", await world.StatesAsync());

        // The three items and the two readings of each.
        Assert.Equal((9, "0"), (note!.Unchecked, await world.Release.Inner.ScalarAsync("SELECT count(*)::text FROM content.export_finding")));
    }

    [DatabaseFact]
    public async Task WhatOnlyWarnsIsToldByItsKindAndStopsNothing()
    {
        await using var world = await ProductionWorld.SentAsync("zqx em 2019");
        var progress = new ReleaseProgress();

        var made = await world.MakeAsync(progress: progress);

        var warnings = (await world.NoteAsync(progress))!.Warnings;
        Assert.Equal((true, "ready:made"), (made, await world.StatesAsync()));
        Assert.Contains(ResidueKind.Year, warnings);
        Assert.Equal(warnings.Distinct(), warnings);
    }

    [DatabaseFact]
    public async Task WhatOnlyWarnsIsAlsoToldWhenAResidueStopsTheProduction()
    {
        await using var world = await ProductionWorld.SentAsync(Planted + " em 2019");
        var progress = new ReleaseProgress();

        _ = await world.MakeAsync(progress: progress);

        Assert.Equal("blocked:10", await world.StatesAsync());
        Assert.Contains(ResidueKind.Year, (await world.NoteAsync(progress))!.Warnings);
    }

    [DatabaseFact]
    public async Task SetThatIsNoLongerTheOneApprovedStopsAtTheRequest()
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.Release.EmptyOneAsync();
        var progress = new ReleaseProgress();

        _ = await world.MakeAsync(progress: progress);

        Assert.Equal("blocked:3", await world.StatesAsync());
        Assert.NotNull((await world.NoteAsync(progress))!.View);
    }

    [DatabaseFact]
    public async Task ReportOpenedAfterTheApprovalStopsAtTheReports()
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.Release.ReportOneAsync();

        var made = await world.MakeAsync();

        Assert.Equal((true, "blocked:5"), (made, await world.StatesAsync()));
        Assert.Contains(";conferencia=5;", await world.Release.Inner.ScalarAsync("SELECT reference FROM public.custody_event WHERE step = 'export_blocked'"), StringComparison.Ordinal);
    }

    [DatabaseFact]
    public async Task ItemEmptiedDuringTheProductionIsNotDelivered()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var asked = await world.Release.Inner.ScalarAsync("SELECT selection_digest FROM content.export_request");
        var progress = new ReleaseProgress();
        world.WhenAt(ExportRunCheck.Cases, progress, await world.SendAgainAsync(), world.Release.EmptyOneAsync);

        var made = await world.MakeAsync(progress: progress);

        Assert.Null(world.Release.Key.BeforeNextReading);
        Assert.Equal((true, "blocked:3"), (made, await world.StatesAsync()));
        Assert.NotEqual(asked, (await world.NoteAsync(progress))!.View!.Selection.Digest);
    }

    [DatabaseFact]
    public async Task InterruptedRunStartsOver()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var progress = new ReleaseProgress();
        world.WhenAt(ExportRunCheck.Residue, progress, await world.SendAgainAsync(), () => throw new OperationCanceledException());

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => world.MakeAsync(progress: progress));
        var interrupted = await world.StatesAsync();
        var made = await world.MakeAsync();

        Assert.Equal(("queued", true, "ready:made", 2), (interrupted, made, await world.StatesAsync(), world.Sent.Count));
    }

    [DatabaseTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task KeyThatIsNotReadLeavesTheProductionToBeMadeAgain(bool isManual)
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.SealAsync(CustodyAuthor.Person(world.Release.Inner.Curator));
        var progress = new ReleaseProgress();
        world.Release.Key.IsLost = true;

        var kept = await world.MakeAsync(isManual, progress);
        var (state, note) = (await world.StatesAsync(), await world.NoteAsync(progress));
        world.Release.Key.IsLost = false;
        var made = await world.MakeAsync(isManual, progress);

        Assert.Equal((false, "queued", true), (kept, state, note!.IsPutOff));
        Assert.Equal((true, "ready:made"), (made, await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task TextWhoseLabelIsNotLoadedLeavesTheProductionToBeMadeAgain()
    {
        await using var world = await ProductionWorld.SentAsync();
        var progress = new ReleaseProgress();
        world.Release.Key.Unloaded = "texto-bruto/1/v1";

        var kept = await world.MakeAsync(progress: progress);
        var (state, note) = (await world.StatesAsync(), await world.NoteAsync(progress));
        world.Release.Key.Unloaded = null;
        var made = await world.MakeAsync(progress: progress);

        Assert.Equal((false, "queued", ExportRunCheck.Residue, true), (kept, state, note!.At, note.IsPutOff));
        Assert.Equal((true, "ready:made"), (made, await world.StatesAsync()));
    }

    [DatabaseTheory]
    [InlineData("seal_recorded", "40001")]
    [InlineData("seal_recorded", "57P01")]
    [InlineData("pseudonymized_text_read", "40P01")]
    [InlineData("pseudonymized_text_read", "57014")]
    [InlineData("export_produced", "40P01")]
    [InlineData("export_produced", "57014")]
    [InlineData("export_produced", "57P01")]
    public async Task FailureOfTheDatabaseAtAnEventLeavesTheProductionToBeMadeAgain(string step, string sqlState)
    {
        await using var world = await ProductionWorld.SentAsync();
        var progress = new ReleaseProgress();
        await world.FailAtAsync(step, sqlState);

        _ = await Record.ExceptionAsync(() => world.MakeAsync(progress: progress));
        var (state, note) = (await world.StatesAsync(), await world.NoteAsync(progress));
        await world.Release.Inner.Submissions.Database.ExecuteAsSuperuserAsync("DROP TRIGGER a_zqx_fails ON public.custody_event");
        var made = await world.MakeAsync(progress: progress);

        Assert.Equal(("queued", true), (state, note!.IsPutOff));
        Assert.Equal((true, "ready:made"), (made, await world.StatesAsync()));
        Assert.All(world.Log.Lines, line => Assert.DoesNotContain("zqx", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task SealThatTheDatabaseRefusesForGoodEndsTheProductionAtTheSeal()
    {
        await using var world = await ProductionWorld.SentAsync();
        var progress = new ReleaseProgress();
        await world.FailAtAsync("seal_recorded", "42501");

        var made = await world.MakeAsync(progress: progress);
        var note = await world.NoteAsync(progress);

        Assert.Equal((true, "blocked:2"), (made, await world.StatesAsync()));
        Assert.Equal((ExportRunCheck.Seal, false, false), (note!.At, note.IsPutOff, note.IsUnsealed));
    }

    [DatabaseFact]
    public async Task BrokenChainLeavesTheProductionToBeMadeAgain()
    {
        await using var world = await ProductionWorld.SentAsync();
        await world.Release.Inner.BreakTheChainAsync();
        var progress = new ReleaseProgress();

        var made = await world.MakeAsync(progress: progress);

        Assert.Equal((false, "queued"), (made, await world.StatesAsync()));
        Assert.True((await world.NoteAsync(progress))!.IsPutOff);
    }

    [DatabaseTheory]
    [InlineData(false, ExportRunCheck.Residue, "blocked:10")]
    [InlineData(true, ExportRunCheck.Chain, "blocked:3")]
    public async Task FailureOfTheSetItselfEndsTheProductionAtTheCheckBeingMade(bool isManual, ExportRunCheck check, string state)
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var progress = new ReleaseProgress();
        world.WhenAt(check, progress, await world.SendAgainAsync(), () => throw new InvalidOperationException("zqx"));

        var made = await world.MakeAsync(isManual, progress);

        Assert.Equal((true, state), (made, await world.StatesAsync()));
        Assert.Contains(world.Log.Lines, line => line.EndsWith("falha InvalidOperationException", StringComparison.Ordinal));
        Assert.All(world.Log.Lines, line => Assert.DoesNotContain("zqx", line, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task ProductionThatIsBeingClosedAfterAFailureIsNotToldAsPutOff()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var progress = new ReleaseProgress();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task closing = Task.CompletedTask;
        ReleaseProgressNote? during = null;
        world.WhenAt(ExportRunCheck.Chain, progress, await world.SendAgainAsync(), async () =>
        {
            closing = SubmissionContention.WhilePendingAsync(
                world.Release.Inner.Submissions, () => Task.FromResult(held.TrySetResult()), async () => during = await world.NoteAsync(progress));
            await (await Task.WhenAny(held.Task, closing));
            throw new InvalidOperationException("zqx");
        });

        var made = await world.MakeAsync(isManual: true, progress);
        await closing;

        Assert.False(during!.IsPutOff);
        Assert.Equal((true, "blocked:3"), (made, await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task FailureOfTheSetOverABreakNotYetFoundLeavesTheProductionToBeMadeOverTheGoodCopy()
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var (inner, progress) = (world.Release.Inner, new ReleaseProgress());
        world.WhenAt(ExportRunCheck.Chain, progress, await world.SendAgainAsync(), () => throw new InvalidOperationException("zqx"));
        var last = await inner.ScalarAsync("SELECT max(sequence)::text FROM public.custody_event");
        await inner.ChangeTheChainAsync("UPDATE public.custody_event SET item_id = item_id + 1 WHERE sequence = 1");

        var waiting = (await world.MakeAsync(isManual: true, progress), await world.StatesAsync());
        var written = await inner.ScalarAsync($"SELECT string_agg(step || ':' || reason, ',' ORDER BY sequence) FROM public.custody_event WHERE sequence > {last}");
        var note = await world.NoteAsync(progress);

        // The good copy is the chain as it was before the break, with nothing written after it.
        await inner.ChangeTheChainAsync($"UPDATE public.custody_event SET item_id = item_id - 1 WHERE sequence = 1; DELETE FROM public.custody_event WHERE sequence > {last}");
        var made = (await world.MakeAsync(progress: progress), await world.StatesAsync());

        Assert.Equal(((false, "queued"), true), (waiting, note!.IsPutOff));
        Assert.Equal("verify_chain:verification_failed", written);
        Assert.Equal((true, "ready:made"), made);
        Assert.Contains(world.Log.Lines, line => line.EndsWith("falha InvalidOperationException", StringComparison.Ordinal));
    }

    [DatabaseTheory]
    [InlineData("57P01")]
    [InlineData("42501")]
    public async Task FailureOfTheSetWhoseChainCannotBeCheckedEitherLeavesTheProductionToBeMadeAgain(string sqlState)
    {
        await using var world = await ProductionWorld.ApprovedAsync();
        var progress = new ReleaseProgress();
        world.WhenAt(ExportRunCheck.Chain, progress, await world.SendAgainAsync(), () => throw new InvalidOperationException("zqx"));
        await world.FailAtAsync("verify_chain", sqlState);

        _ = await Record.ExceptionAsync(() => world.MakeAsync(isManual: true, progress));
        var (state, note) = (await world.StatesAsync(), await world.NoteAsync(progress));
        await world.Release.Inner.Submissions.Database.ExecuteAsSuperuserAsync("DROP TRIGGER a_zqx_fails ON public.custody_event");
        var made = await world.MakeAsync(progress: progress);

        Assert.Equal(("queued", true), (state, note!.IsPutOff));
        Assert.Equal((true, "ready:made"), (made, await world.StatesAsync()));
    }

    [DatabaseFact]
    public async Task ProductionOfADomainIsNotMadeForAnother()
    {
        await using var world = await ProductionWorld.SentAsync();

        var made = await world.Production().StepAsync(SubmissionWorld.Domain + 1, Token);

        Assert.Equal((null, "queued", 0), (made, await world.StatesAsync(), world.Sent.Count));
    }

    /// <summary>The files of the request, gathered again as the production gathers them.</summary>
    private static async Task<IReadOnlyList<DatasetFile>> FilesOfAsync(ProductionWorld world)
    {
        var selections = world.Release.Selections;
        var asked = await ExportListing.RequestAsync(world.Release.Inner.Submissions.DataSource, ContentActor.Of(SystemWork.Assignment), SubmissionWorld.Domain, world.Request, Token);
        var view = await selections.OfAsync(SubmissionWorld.Domain, asked!, Token);
        var gathered = await selections.GatherAsync(new ReleaseAsk(SubmissionWorld.Domain, asked!.Campaign, new ExportRequest(asked.Condition, asked.LeavesOut), view!.Selection), Token);
        return DatasetWriter.Of(gathered.Content!);
    }

    /// <summary>The records of the file of the items, in its order.</summary>
    private static async Task<List<JsonElement>> ItemsOfAsync(ProductionWorld world)
    {
        var items = (await FilesOfAsync(world)).Single(file => file.Name == DatasetWriter.ItemsName);
        return [.. Encoding.UTF8.GetString(items.Content.Span).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonSerializer.Deserialize<JsonElement>(line))];
    }
}
