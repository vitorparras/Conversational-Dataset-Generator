using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>Two conversations read whole, of which one could not be decided at all: the other leaves by the codes of its items, and nothing the base knows them by goes along.</summary>
[Trait("Category", "Database")]
public sealed class ReleaseConversationTests
{
    /// <summary>Where the numbers of the materials and of the items start, far from any count the files have.</summary>
    private const long Start = 7310000011;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task ConversationNobodyDecidedStopsNothingAndItsReadingsAreCounted()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var (campaign, leaving, _) = await ConversationsAsync(ready);
        var codes = await CampaignCase.ItemCodesAsync(ready.World);

        var files = await ReleaseCase.FilesAsync(ready, campaign);

        var first = leaving.Select(item => codes[item]).Order(StringComparer.Ordinal).First();
        Assert.Equal([first, first, first], ReleaseCase.LinesOf(files, "itens.jsonl").Select(line => (string?)line["conversa"]));
        var whole = Assert.Single(ReleaseCase.LinesOf(files, "anotacoes.jsonl"), line => (string?)line["alvo"] == "conversa");
        Assert.Equal(first, (string?)whole["codigo"]);
        Assert.All(ReleaseCase.LinesOf(files, "fora.jsonl"), line => Assert.Equal("item", (string?)line["alvo"]));
        Assert.Equal(1, (int)ReleaseCase.ObjectOf(files, "manifesto.json")["leituras_do_todo_fora"]!);
    }

    [DatabaseFact]
    public async Task NothingOutsideTheFilesIsNamed()
    {
        await using var ready = await ReleaseCase.CreateAsync();
        var (campaign, leaving, others) = await ConversationsAsync(ready);
        var names = await ready.World.Content.Database.FirstColumnAsOwnerAsync("SELECT name FROM public.person");
        var numbers = others.Concat(leaving).Select(number => number.ToString(CultureInfo.InvariantCulture)).ToList();

        var files = await ReleaseCase.FilesAsync(ready, campaign);

        Assert.All(others.Concat(leaving), number => Assert.True(number >= Start));
        Assert.NotEmpty(names);
        Assert.All(files.Values, text => Assert.All([.. names, .. numbers, "bruto zqx", "sanitizado zqx"], secret => Assert.DoesNotContain(secret, text, StringComparison.Ordinal)));
    }

    /// <summary>A closed campaign over a conversation of three items decided and one of an item nobody decided, each with a reading of the whole; the others are the two and that item.</summary>
    private static async Task<(long Campaign, IReadOnlyList<long> Leaving, IReadOnlyList<long> Others)> ConversationsAsync(MeasurementCase ready)
    {
        var world = ready.World;
        _ = await world.Content.AsSuperuserAsync(
            "SELECT setval(pg_get_serial_sequence('content.item_text', 'id'), @start), setval(pg_get_serial_sequence('content.ingestion_batch', 'id'), @start)", ("start", Start));
        var (decided, leaving) = await world.MaterialAsync("conversation", 3, covered: false);
        var (undecided, staying) = await world.MaterialAsync("conversation", 1, covered: false);
        var campaigns = new Campaigns(world.Content.DataSource, TimeProvider.System, CampaignCase.Drawing);
        var act = new CampaignAct(1, world.Curator);
        Assert.Equal(CampaignOutcome.Done, (await campaigns.OpenAsync(act, Declared(world), CampaignCase.Setting, Token)).Outcome);
        foreach (var row in leaving.SelectMany((item, index) => new[] { world.First, world.Second }
                .Select(person => SeededAnnotations.Row(1, person, item, index == 0 ? MeasurementCase.CategoryA : MeasurementCase.CategoryB)))
            .Concat(new[] { decided, undecided }.Select(batch => SeededAnnotations.Row(1, world.First, item: null) with { BatchId = batch })))
        {
            Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(world, row)).Outcome);
        }

        await ReleaseCase.UndecidedAsync(ready, [.. staying]);
        var campaign = Assert.IsType<Campaign>(await campaigns.LatestAsync(1, Token)).Id;
        await ReleaseCase.JudgeAsync(ready, campaign);
        return (campaign, leaving, [decided, undecided, .. staying]);
    }

    private static CampaignDeclaration Declared(AssignmentWorld world) => new()
    {
        Form = "conversation",
        People = [world.First, world.Second],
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
}
