using System.Data;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What a divergence meets while it is open: the emptying of its item at the same moment it is resolved, and a new version of the taxonomy between its two readings.</summary>
[Trait("Category", "Database")]
public sealed class DivergenceCrossingTests
{
    private const string HeldEvent = "INSERT INTO public.custody_event (actor_system, item_kind, item_id, step, reason) VALUES (true, 'person', 1, 'person_created', 'administrative_act')";
    private const string NewerVersion =
        "INSERT INTO content.taxonomy_version (domain_id, version, digest, categories, axis_values, undecided_reasons) "
        + "SELECT domain_id, 'ensaio-2', repeat('b', 64), categories, axis_values, 'zqx-motivo-novo' FROM content.taxonomy_version";
    private const string Steps = "SELECT step FROM public.custody_event WHERE step IN ('divergence_resolved', 'item_emptied') ORDER BY sequence";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ResolutionAndEmptyingAtOnceNeverLeaveAResolutionAfterTheEmptying()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await ready.DivergeAsync();
        Task<ResolutionOutcome> resolving;
        Task emptying;
        await using (var holding = await ContentTransaction.BeginAsync(ready.World.Content.DataSource, ready.World.Content.Actor, 1, IsolationLevel.Serializable, Token))
        {
            await using var held = holding.CreateCommand(HeldEvent);
            _ = await held.ExecuteNonQueryAsync(Token);
            resolving = ready.ResolveAsync(divergence, ResolutionMotive.Other, first);
            emptying = ready.EmptyAsync();
            await Contention.UntilSomeoneWaitsAsync(ready.World.Content, sessions: 2);
            await holding.CommitAsync(Token);
        }

        await Task.WhenAll(resolving, emptying).WaitAsync(TimeSpan.FromSeconds(30), Token);

        var kept = await ready.World.AsAsync(ContentActor.Of(SystemWork.Assignment), "SELECT count(*) FROM content.resolution");
        var ended = (await resolving, string.Join(',', await ready.World.Content.Database.FirstColumnAsOwnerAsync(Steps)), kept);
        Assert.Contains(ended, new[] { (ResolutionOutcome.Resolved, "divergence_resolved,item_emptied", (object?)1L), (ResolutionOutcome.NotFound, "item_emptied", 0L) });
        Assert.Empty((await ready.Divergences.QueueAsync(1, ready.World.Arbiter, Token)).Open);
    }

    [DatabaseFact]
    public async Task VersionThatChangesBetweenTheReadingsDoesNotChangeTheReasonsOfTheDivergence()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        _ = await ready.ReadAsync(ready.Item, ready.World.First);
        var changed = new TaxonomyVersionRow(
            1, "zqx-dominio-1", "ensaio-2", new string('b', 64), "zqx-cat-a\nzqx-cat-b", "zqx-eixo/baixo\nzqx-eixo/alto", "zqx-motivo-novo");
        var refused = await new TaxonomyVersions(ready.World.Content.DataSource).RecordAsync([changed], Token);
        await using (var changing = await ContentTransaction.BeginAsync(ready.World.Content.DataSource, ContentActor.Of(SystemWork.Taxonomy), 1, Token))
        {
            // The service refuses the version while the campaign is open, so it goes straight into the database, as a copy would bring it.
            await using var inserted = changing.CreateCommand(NewerVersion);
            Assert.Equal(1, await inserted.ExecuteNonQueryAsync(Token));
            await changing.CommitAsync(Token);
        }

        _ = await ready.ReadAsync(ready.Item, ready.World.Second, DivergenceCase.CategoryB);
        var divergence = Assert.NotNull((await ready.StandingOfAsync(ready.Item)).DivergenceId);
        var read = await ready.Divergences.ReadAsync(1, divergence, ready.World.Arbiter, Token);
        Assert.NotNull(read);
        var ofTheNew = await ready.DecideAsync(divergence, ResolutionMotive.TaxonomyReason, reason: "zqx-motivo-novo");
        var ofItsOwn = await ready.DecideAsync(divergence, ResolutionMotive.TaxonomyReason, reason: "fora-da-taxonomia");

        Assert.Contains("há campanha aberta na versão 'ensaio-1'", refused, StringComparison.Ordinal);
        Assert.Equal(["contexto-insuficiente", "fora-da-taxonomia"], read.UndecidedReasons);
        Assert.Equal((ResolutionOutcome.MotiveNotListed, ResolutionOutcome.Resolved), (ofTheNew, ofItsOwn));
    }
}
