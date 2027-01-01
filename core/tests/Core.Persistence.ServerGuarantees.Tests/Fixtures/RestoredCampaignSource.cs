using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Measuring;
using Core.Persistence.Content.Opinions;
using Core.Persistence.Content.Writing;
using Core.Persistence.Domains;
using Core.Persistence.Tests.Content;
using Npgsql;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>
/// A database whose annotation went through everything it may. In the first domain, by the flows of the system: a campaign of three items drawn for two people, two of the items read by both and diverging,
/// one divergence resolved, a measurement, an opinion, an example withheld, one of the people without the grant, the campaign closed and an item emptied; and an assignment of before the campaigns, which has
/// no event. In the second, seeded: a campaign closed with nothing in it, and one open with an annotation and the assignments of the rule, one of them taken and given back by a person.
/// </summary>
[SuppressMessage("Design", "CA1515", Justification = "xunit builds the class fixture and the public test classes take it in their constructors.")]
public sealed class RestoredCampaignSource : IAsyncLifetime
{
    private const long First = 1;
    private const long Second = 3;
    private const long Arbiter = 4;
    private const long Evaluator = 5;
    private const long Curator = 6;

    private FidelityWorld? world;

    internal FidelityWorld World => world ?? throw new InvalidOperationException("The source was not started.");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Every item for every person, in order, and none that comes back.
    private static CampaignDrawing Drawing => new(
        (_, codes, readers, _, _) => codes.Keys.ToDictionary(person => person, _ => (IReadOnlyList<long>)[.. readers.Keys.Order()]), (_, readers) => readers.Count, (_, _) => 100, (_, _, _, _, _) => []);

    public async ValueTask InitializeAsync()
    {
        world = await FidelityWorld.CreateAsync();
        await world.RunAsOwnerAsync(
        [
            "INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação'), ('zqx-arbitra', 'Arbitragem'), ('zqx-avaliadora', 'Avaliação'), ('zqx-curadora', 'Curadoria do acervo')",
            .. SeededGrants.FollowingTheRegistry,
            .. SeededBatches.StatementsOfForm(1, "comment"),
        ]);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        await SeededAnnotations.VersionAsync(world.DataSource, 2);
        await AssignBeforeTheCampaignsAsync();
        await CampaignAsync();
        await SeedTheSecondDomainAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (world is not null)
        {
            await world.DisposeAsync();
        }
    }

    private async Task AssignBeforeTheCampaignsAsync()
    {
        var item = await World.Writer.AddPseudonymizedItemAsync(1, Text("antigo"), Token);
        await World.RunAsSuperuserAsync(
            $"ALTER TABLE content.assignment DISABLE TRIGGER USER; INSERT INTO content.assignment (domain_id, person_id, item_id, removed_at) VALUES (1, {First}, {item}, now()); "
            + "ALTER TABLE content.assignment ENABLE TRIGGER USER");
    }

    private async Task CampaignAsync()
    {
        var batch = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(World.DataSource, 1, "SELECT max(id) FROM content.ingestion_batch"));
        var items = (await World.Writer.Inner.AddPseudonymizedItemsAsync(1, new NewItemGroup(batch, [Text("um"), Text("dois"), Text("tres")]), Token)).ItemIds;
        var campaigns = new Campaigns(World.DataSource, TimeProvider.System, Drawing);
        var curator = new CampaignAct(1, Curator);
        Assert.Equal(CampaignOutcome.Done, (await campaigns.OpenAsync(curator, Declared(), new CampaignSetting(SeededAnnotations.Version, Suggests: true), Token)).Outcome);
        var campaign = (await campaigns.LatestAsync(1, Token))!.Id;

        await DivergeAsync([items[0], items[2]]);
        await EvaluateAsync(campaign);
        using (var custody = SyntheticCustody.Holding("texto-bruto/1/v1"))
        {
            var examples = new TaxonomyExamples(SeededAnnotations.Version, [new CategoryExample("zqx-cat-a", "exemplo zqx")]);
            await new ExampleWithholding(World.DataSource, custody.Content).WithholdAsync(1, examples, ["um exemplo zqx inteiro"], Token);
        }

        await using var owner = NpgsqlDataSource.Create(World.OwnerConnectionString);
        Assert.Equal(DomainGrantOutcome.Revoked, await new DomainGrantRegistry(owner).RevokeAsync("zqx-anotadora-b", "zqx-domain-a", Token));
        Assert.Equal(CampaignOutcome.Done, (await campaigns.CloseAsync(curator, campaign, Token)).Outcome);
        var emptying = new ItemEmptying(ContentActor.Person(Curator), 1, items[0], EmptyingMotive.ContractRequirement, "PROT-2026/0042");
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(World.DataSource).EmptyAsync(emptying, Token)).Outcome);
    }

    // The two people read each item and diverge, and the first divergence is resolved.
    private async Task DivergeAsync(long[] items)
    {
        var annotations = new Annotations(World.DataSource, TimeProvider.System, (_, _, _, _, _) => ["categories"]);
        foreach (var item in items)
        {
            foreach (var author in new[] { First, Second })
            {
                var row = await SeededAnnotations.InOpenCampaignAsync(World.DataSource, SeededAnnotations.Row(1, author, item));
                Assert.Equal(AnnotationOutcome.Recorded, (await annotations.RecordAsync(row, Token)).Outcome);
            }
        }

        var divergence = Assert.IsType<long>(await FidelityWorld.InSystemScopeAsync(World.DataSource, 1, "SELECT min(id) FROM content.divergence"));
        var resolution = new DivergenceResolution(1, Arbiter, divergence, ResolutionMotive.NeitherFits);
        Assert.Equal(ResolutionOutcome.Resolved, (await new Divergences(World.DataSource, TimeProvider.System).ResolveAsync(resolution, Token)).Outcome);
    }

    private async Task EvaluateAsync(long campaign)
    {
        var (evaluator, measured) = (new CampaignAct(1, Evaluator), new MeasuredCampaign("""{"all":[]}""", 6, new string('a', 64), [0]));
        var measurements = new Measurements(World.DataSource, TimeProvider.System, _ => measured, (_, _, _, _) => []);
        Assert.Equal(MeasurementOutcome.Kept, (await measurements.MeasureAsync(evaluator, new MeasurementRequest([campaign], EveryReplicated: false, 1), Token)).Outcome);
        var opinions = new ReadinessOpinions(World.DataSource, TimeProvider.System, _ => """{"closed":false}""", _ => measured, (_, _, _, _) => []);
        Assert.Equal(OpinionOutcome.Done, await opinions.IssueAsync(evaluator, campaign, 1, Token));
    }

    private async Task SeedTheSecondDomainAsync()
    {
        var item = await World.Writer.AddPseudonymizedItemAsync(2, Text("quatro"), Token);
        await SeededCampaigns.CoverAsync(World.DataSource.ConnectionString, 2);
        await SeededCampaigns.CloseAsync(World.DataSource.ConnectionString, 2);
        await World.AssignAsync(2);
        _ = await SeededAnnotations.RecordAsync(World.DataSource, 2, First, item);
        Assert.NotEqual(0, await SeededAssignments.TakeAsync(World.DataSource, 2, Curator, Second, item));
        Assert.NotEqual(0, await SeededAssignments.GiveAsync(World.DataSource, 2, Curator, Second, item));
    }

    private static CampaignDeclaration Declared() => new()
    {
        Form = "comment",
        People = [First, Second],
        PairPercent = 100,
        RepeatPercent = 0,
        RepeatDays = 7,
        CountsCategories = true,
        CountsAxes = true,
        Suggestion = false,
        Stop = CampaignStop.OnDate,
        StopOn = new DateOnly(2031, 3, 4),
        FloorPercent = 70,
    };

    private static NewItemText Text(string word) => ItemTexts.PseudonymizedItem($"texto bruto {word} zqx", $"texto sanitizado {word} zqx", $"texto pseudonimizado {word} zqx");
}
