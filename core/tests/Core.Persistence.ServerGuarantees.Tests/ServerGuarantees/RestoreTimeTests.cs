using System.Diagnostics;
using Core.Persistence.Content;
using Core.Persistence.Content.Writing;
using Core.Persistence.ServerGuarantees;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>What conferring the rows with the chain costs a restore, over a copy and over one three times its size: the time is only told, since the machine decides it, and the copy has to come back.</summary>
[Trait("Category", "Database")]
public sealed class RestoreTimeTests(ITestOutputHelper output)
{
    private const string Annotate =
        "ALTER TABLE content.annotation DISABLE TRIGGER USER; "
        + "INSERT INTO content.annotation (domain_id, author_id, taxonomy_version, target_kind, item_id, outcome, categories, principal, principal_derived, axis_values, provenance, "
        + "scope_first_item, scope_last_item, scope_neighbour_read, scope_items_read, support_whole, campaign_id) "
        + "SELECT a.domain_id, a.person_id, '" + SeededAnnotations.Version + "', 'item', a.item_id, 'decided', 'zqx-cat-a', 'zqx-cat-a', false, 'zqx-eixo/alto', 'created', "
        + "a.item_id, a.item_id, false, 1, true, a.campaign_id FROM content.assignment a; "
        + "ALTER TABLE content.annotation ENABLE TRIGGER USER; "
        + "INSERT INTO public.custody_event (actor_person_id, item_kind, item_id, step, reason) SELECT n.author_id, 'annotation', n.id, 'annotation_recorded', 'administrative_act' FROM content.annotation n";

    private const string WithoutTheRows =
        "CREATE OR REPLACE FUNCTION public.restore_rows_unconferred() RETURNS text LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog AS 'SELECT NULL::text'";

    // The first restore only warms the server and the loader up, so that neither of the two compared pays for it.
    [DatabaseTheory]
    [InlineData(500)]
    [InlineData(1500)]
    public async Task LargeCopyComesBackAndTheTimeIsTold(int items)
    {
        await using var world = await AnnotatedAsync(items);
        using var copy = await CopyFolder.OfAsync(world);
        var (sequence, digest) = await CopyFolder.TipOfAsync(world);
        var tip = new RestoreTip(sequence, digest);
        _ = await TimedAsync(copy, tip, WithoutTheRows);

        var unconferred = await TimedAsync(copy, tip, WithoutTheRows);
        var conferred = await TimedAsync(copy, tip, "SELECT 1");

        output.WriteLine($"{items} items, {copy.RowCount} rows, {sequence} events: {conferred.Milliseconds} ms conferring the rows, {unconferred.Milliseconds} ms without it");
        Assert.Equal((RestoreOutcome.Restored, RestoreOutcome.Restored), (conferred.Outcome, unconferred.Outcome));
    }

    private static async Task<FidelityWorld> AnnotatedAsync(int items)
    {
        var world = await FidelityWorld.CreateAsync();
        await world.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação')", .. SeededGrants.FollowingTheRegistry]);
        var texts = Enumerable.Range(0, items).Select(_ => ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"));
        _ = await world.Writer.Inner.AddPseudonymizedItemsAsync(1, new NewItemGroup(1, [.. texts]), TestContext.Current.CancellationToken);
        await world.AssignAsync(1);
        await world.RunAsSuperuserAsync(Annotate);
        return world;
    }

    private static async Task<(RestoreOutcome Outcome, long Milliseconds)> TimedAsync(CopyFolder copy, RestoreTip tip, string before)
    {
        await using var destination = await FidelityWorld.CreateAsync(seeded: false);
        await destination.RunAsSuperuserAsync(before);
        var watch = Stopwatch.StartNew();

        var result = await new RestoreLoader(destination.DataSource, new GuaranteeVerifier(destination.DataSource), TimeProvider.System)
            .LoadAsync(RestoreCopy.Open(copy.Path), tip, TestContext.Current.CancellationToken);

        return (result.Outcome, watch.ElapsedMilliseconds);
    }
}
