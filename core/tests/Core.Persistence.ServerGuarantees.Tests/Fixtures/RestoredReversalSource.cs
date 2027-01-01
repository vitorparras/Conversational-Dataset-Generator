using System.Diagnostics.CodeAnalysis;
using Core.Ingestion.Contracts.Reversal;
using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Reversal;
using Core.Persistence.Tests.Content;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// A database whose reversals went through everything they may, by the flows of the system: in the first domain, a request authorized and revealed whose item was emptied after, one declined and one authorized
/// and not revealed; in the second domain, one authorized and not revealed.
/// </summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class RestoredReversalSource : IAsyncLifetime
{
    private const long Asker = 1;
    private const long Decider = 3;

    private FidelityWorld? world;

    internal FidelityWorld World => world ?? throw new InvalidOperationException("The source was not started.");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        world = await FidelityWorld.CreateAsync();
        await world.RunAsOwnerAsync("INSERT INTO public.person (name, function_name) VALUES ('zqx-curator-2', 'Curadoria do acervo')");
        await world.MakeCuratorAsync();

        var (item, revealed) = await AskedAsync(1);
        await AuthorizeAsync(revealed);
        var revelation = await new ReversalRevelations(world.DataSource, world.Reader, TimeProvider.System).RevealAsync(revealed with { PersonId = Asker }, Token);
        Assert.Equal(ReversalOutcome.Recorded, revelation.Outcome);
        var emptying = new ItemEmptying(ContentActor.Person(Asker), 1, item, EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(world.DataSource).EmptyAsync(emptying, Token)).Outcome);

        var (_, declined) = await AskedAsync(1);
        Assert.Equal(ReversalOutcome.Recorded, (await world.ReversalRequests.DeclineAsync(declined, Token)).Outcome);
        foreach (var domain in new[] { 1, 2 })
        {
            var (_, waiting) = await AskedAsync(domain);
            await AuthorizeAsync(waiting);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (world is not null)
        {
            await world.DisposeAsync();
        }
    }

    // Asks for the reversal of the marker of a new item of the domain; answers the item and the act of who decides on the request.
    private async Task<(long Item, ReversalAct Act)> AskedAsync(int domain)
    {
        var marker = PseudonymizedTexts.Draw(1)[0];
        var item = await World.Writer.AddPseudonymizedItemAsync(domain, PseudonymizedTexts.Holding(marker), Token);
        var draft = new ReversalRequestDraft { Item = $"{item}", Marker = marker, Term = "30", Reason = "zqx-porque", Use = "zqx-uso" };
        var asked = await World.ReversalRequests.AskAsync(domain, Asker, draft, Token);
        Assert.Equal(ReversalOutcome.Recorded, asked.Outcome);
        return (item, new ReversalAct(domain, Assert.NotNull(asked.Id), Decider));
    }

    private async Task AuthorizeAsync(ReversalAct act) =>
        Assert.Equal(ReversalOutcome.Recorded, (await World.ReversalRequests.AuthorizeAsync(act, DateTimeOffset.UtcNow.AddDays(5), Token)).Outcome);
}
