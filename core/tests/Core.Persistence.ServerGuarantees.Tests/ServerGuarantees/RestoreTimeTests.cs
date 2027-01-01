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

    // The conference is the one of the restore, and only its time is kept, so one restore tells both.
    private const string TimeTheRows =
        "ALTER FUNCTION public.restore_rows_unconferred() RENAME TO restore_rows_timed; "
        + "CREATE TABLE public.zqx_time (milliseconds bigint NOT NULL); "
        + "GRANT SELECT ON public.zqx_time TO PUBLIC; "
        + "CREATE FUNCTION public.restore_rows_unconferred() RETURNS text LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $timed$ "
        + "DECLARE began timestamptz := clock_timestamp(); refused text := public.restore_rows_timed(); "
        + "BEGIN INSERT INTO public.zqx_time VALUES (1000 * extract(epoch FROM clock_timestamp() - began)); RETURN refused; END $timed$";

    [DatabaseTheory]
    [InlineData(500)]
    [InlineData(1500)]
    public async Task LargeCopyComesBackAndTheTimeIsTold(int items)
    {
        await using var world = await AnnotatedAsync(items);
        using var copy = await CopyFolder.OfAsync(world);
        var (sequence, digest) = await CopyFolder.TipOfAsync(world);
        await using var destination = await FidelityWorld.CreateAsync(seeded: false);
        await destination.RunAsSuperuserAsync(TimeTheRows);
        var watch = Stopwatch.StartNew();

        var result = await new RestoreLoader(destination.DataSource, new GuaranteeVerifier(destination.DataSource), TimeProvider.System)
            .LoadAsync(RestoreCopy.Open(copy.Path), new RestoreTip(sequence, digest), TestContext.Current.CancellationToken);

        var whole = watch.ElapsedMilliseconds;
        var conferring = Assert.Single(await destination.OwnerColumnAsync("SELECT milliseconds::text FROM public.zqx_time"));
        output.WriteLine($"{items} items, {copy.RowCount} rows, {sequence} events: {whole} ms the whole restore, {conferring} ms of it conferring the rows");
        Assert.Equal(RestoreOutcome.Restored, result.Outcome);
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
}
