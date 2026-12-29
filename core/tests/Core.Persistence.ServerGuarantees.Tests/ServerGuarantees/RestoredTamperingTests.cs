using Core.Persistence.Content.Exporting;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Tampering;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The good copy put back into a new database after the chain broke: the export is produced again with no further act when nobody recorded a tampering, and a copy made after the record brings it back,
/// with the production still waiting.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredTamperingTests
{
    private const string LastRun = "SELECT max(id) FROM content.export_run";
    private const string Break =
        "ALTER TABLE public.custody_event DISABLE TRIGGER custody_event_never_changed; UPDATE public.custody_event SET occurred_at = occurred_at - interval '1 second' WHERE sequence = 1; "
        + "ALTER TABLE public.custody_event ENABLE ALWAYS TRIGGER custody_event_never_changed";

    private static readonly string Selection = new('a', 64);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ProductionIsMadeOverTheGoodCopyWithNoFurtherActWhenNobodyRecordedATampering()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: RestoredExportRequestTests.AskedAsync);
        await copied.World.RunAsSuperuserAsync(Break);
        await using var restored = await RestoredCopy.LoadAsync(copied);
        var run = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(restored.App, 1, LastRun));

        var found = await copied.World.ExportRuns.CheckAsync(1, run, Selection, Token);
        var overTheBroken = await ProduceAsync(copied.World.ExportRuns, run);
        var foundInTheGood = await RunsOf(restored).CheckAsync(1, run, Selection, Token);
        var overTheGood = await ProduceAsync(RunsOf(restored), run);

        Assert.Equal((ExportRunCheck.Chain, null), (found?.StoppedAt, foundInTheGood));
        Assert.Equal((ExportRunOutcome.NotRecorded, CustodyOutcome.ChainBroken), (overTheBroken.Outcome, overTheBroken.Refusal?.Outcome));
        Assert.Equal(ExportRunOutcome.Ready, overTheGood.Outcome);
        Assert.Equal(0L, await FidelityWorld.InSystemScopeAsync(restored.App, 1, "SELECT count(*) FROM public.custody_event WHERE step IN ('tampering_recorded', 'tampering_decided')"));
    }

    [DatabaseFact]
    public async Task CopyMadeAfterTheRecordBringsItBackWithTheDecisionOfTheOtherDomain()
    {
        await using var copied = await CopiedWorld.CreateAsync(seed: TamperedAsync);

        await using var restored = await RestoredCopy.LoadAsync(copied);

        var records = new TamperingRecords(restored.App, TimeProvider.System);
        var run = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(restored.App, 1, LastRun));
        var waiting = await ProduceAsync(RunsOf(restored), run);
        Assert.Equal(("zqx-laudo/1", null), ((await records.PendingAsync(1, Token))?.Document, await records.PendingAsync(2, Token)));
        Assert.Equal((ExportRunOutcome.NotRecorded, CustodyOutcome.ChainBroken), (waiting.Outcome, waiting.Refusal?.Outcome));
    }

    // Recorded with a production waiting by who has left the administration since, and decided on in the second domain alone.
    private static async Task TamperedAsync(FidelityWorld world)
    {
        await RestoredExportRequestTests.AskedAsync(world);
        await world.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-admin', 'Administração técnica')");
        var administrator = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(world.DataSource, 1, "SELECT id FROM public.person WHERE name = 'zqx-admin'"));
        var records = new TamperingRecords(world.DataSource, TimeProvider.System);
        Assert.Equal(TamperingOutcome.Recorded, await records.RecordAsync(administrator, "zqx-laudo/1", Token));
        var seen = Assert.IsType<PendingTampering>(await records.PendingAsync(2, Token)).Sequence;
        Assert.Equal(TamperingOutcome.Recorded, await records.DecideAsync(2, 1, seen, "zqx-decisao/1", Token));
        await world.RunAsOwnerAsync($"UPDATE public.person SET function_name = 'Auditoria' WHERE id = {administrator}");
    }

    private static ExportRuns RunsOf(RestoredCopy restored) => new(restored.App, new CustodyVerifier(restored.App, TimeProvider.System), TimeProvider.System);

    private static Task<ExportRunResult> ProduceAsync(ExportRuns runs, long run) => runs.ProduceAsync(
        1, run, new ExportRunDigests(_ => Selection, new string('b', 64)), new ExportRunVersions("0.1.0", new string('c', 64)), Token);
}
