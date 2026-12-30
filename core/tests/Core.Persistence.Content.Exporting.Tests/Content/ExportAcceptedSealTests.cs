using Core.Persistence.Content;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Fixtures;
using static Core.Persistence.Tests.Content.SeededExportRequests;
using static Core.Persistence.Tests.Content.SeededExportRuns;

namespace Core.Persistence.Tests.Content;

/// <summary>The seal a production accepts is one that left the control of the database and counts the event of the approval, by the sequence and never by the moment.</summary>
[Trait("Category", "Database")]
public sealed class ExportAcceptedSealTests
{
    private const string Approval = "SELECT sequence FROM public.custody_event WHERE step = 'export_approved'";

    private const string KeptByAPerson =
        "INSERT INTO public.custody_event (actor_person_id, actor_system, item_kind, item_id, step, reason) VALUES (@person, false, 'custody_chain', @events, 'seal_recorded', 'administrative_act')";

    [DatabaseFact]
    public async Task SealIsComparedByTheSequenceOfTheApprovalAndNeverByTheMoment()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var approval = (long)(await world.ScalarAsync(Approval))!;

        await KeepAsync(world, approval - 1);
        var before = await AcceptedAsync(world, request);
        await KeepAsync(world, approval);
        var same = await AcceptedAsync(world, request);
        await KeepAsync(world, approval + 1);
        var after = await AcceptedAsync(world, request);

        Assert.Equal((null, approval, approval + 1), (before, same, after));
    }

    [DatabaseFact]
    public async Task SealThatCountsAnEventStillToComeIsNotAccepted()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);

        await KeepAsync(world, (long)(await world.ScalarAsync(Approval))! + 100);

        Assert.Null(await AcceptedAsync(world, request));
    }

    // The copy records the seal it carries, which nobody took anywhere yet; the same seal, once sent, counts.
    [DatabaseFact]
    public async Task SealOfTheCopyIsNotAcceptedUntilItIsSent()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);
        var sealer = new ChainSealer(world.DataSource, TimeProvider.System);
        var token = TestContext.Current.CancellationToken;

        var copied = await sealer.RecordAsync(CustodyAuthor.System, token);
        var unsent = await AcceptedAsync(world, request);
        var sent = await sealer.RecordAsync(copied.Seal!, CustodyAuthor.System, token);

        Assert.Null(unsent);
        Assert.NotEqual(copied.Recorded.Sequence, sent.Recorded.Sequence);
        Assert.Equal(copied.Seal!.Events, await AcceptedAsync(world, request));
    }

    [DatabaseFact]
    public async Task SealSentAndSealAPersonKeptAreBothAccepted()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await ApprovedAsync(world);

        var sent = await SealAsync(world, CustodyAuthor.System);
        var afterTheSent = await AcceptedAsync(world, request);
        var kept = await SealAsync(world, CustodyAuthor.Person(Curator));

        Assert.Equal((sent, kept), (afterTheSent, await AcceptedAsync(world, request)));
    }

    [DatabaseFact]
    public async Task RequestNotApprovedAcceptsNoSeal()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world);
        _ = await SealAsync(world, CustodyAuthor.System);

        Assert.Null(await AcceptedAsync(world, request));
    }

    private static async Task KeepAsync(ContentWorld world, long events) =>
        _ = await world.InDomainAsync(ContentActor.Person(Curator), 1, KeptByAPerson, ("person", Curator), ("events", events));

    private static async Task<long?> AcceptedAsync(ContentWorld world, long request) =>
        await world.InDomainAsync(ContentActor.Of(SystemWork.Assignment), 1, "SELECT public.export_accepted_seal(@request)", ("request", request)) as long?;
}
