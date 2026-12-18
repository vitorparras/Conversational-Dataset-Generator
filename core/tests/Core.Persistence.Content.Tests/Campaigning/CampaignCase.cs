using System.Diagnostics.CodeAnalysis;
using Core.Persistence.Content;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A domain with two comments and a document accepted, two people who annotate and no campaign, and the piece of production that opens and closes one.</summary>
internal sealed class CampaignCase : IAsyncDisposable
{
    internal const string Count = "SELECT count(*) FROM content.campaign";

    internal static readonly CampaignSetting Setting = new(SeededAnnotations.Version, Suggests: true);

    private CampaignCase(AssignmentWorld world, IReadOnlyList<long> comments, long document)
    {
        World = world;
        (Comments, Document) = (comments, document);
        Campaigns = new Campaigns(world.Content.DataSource, TimeProvider.System);
    }

    internal AssignmentWorld World { get; }

    internal Campaigns Campaigns { get; }

    /// <summary>The items the declaration of the case is about.</summary>
    internal IReadOnlyList<long> Comments { get; }

    /// <summary>The item it is not about.</summary>
    internal long Document { get; }

    internal CampaignAct Curator => new(1, World.Curator);

    /// <summary>A declaration with nothing missing, about the comments and with both who annotate.</summary>
    internal CampaignDeclaration Declared => new()
    {
        Form = "comment",
        People = [World.First, World.Second],
        PairPercent = 20,
        RepeatPercent = 5,
        RepeatDays = 7,
        CountsCategories = true,
        CountsAxes = true,
        Suggestion = false,
        Stop = CampaignStop.OnDate,
        StopOn = new DateOnly(2031, 3, 4),
        FloorPercent = 70,
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [SuppressMessage("Reliability", "CA2000", Justification = "The world goes to the case that is returned, which disposes it.")]
    internal static async Task<CampaignCase> CreateAsync()
    {
        var world = await AssignmentWorld.CreateAsync();
        var (_, comments) = await world.MaterialAsync("comment", 2, covered: false);
        var (_, documents) = await world.MaterialAsync("document", 1, covered: false);
        return new CampaignCase(world, comments, documents[0]);
    }

    /// <summary>Assigns the item to the person, who then annotates it by the piece of production alone, which opens no campaign.</summary>
    internal static async Task<AnnotationOutcome> AnnotateAsync(AssignmentWorld world, long item, long person)
    {
        Assert.True((await world.AssignAsync(item, person)).Outcome is AssignmentOutcome.Assigned or AssignmentOutcome.AlreadyAssigned);
        return (await new Annotations(world.Content.DataSource, TimeProvider.System).RecordAsync(SeededAnnotations.Row(1, person, item), Token)).Outcome;
    }

    internal Task<CampaignResult> OpenAsync(CampaignDeclaration declared) => Campaigns.OpenAsync(Curator, declared, Setting, Token);

    /// <summary>Opens the campaign of the case and answers it as it is read back.</summary>
    internal async Task<Campaign> OpenedAsync()
    {
        Assert.Equal(CampaignOutcome.Done, (await OpenAsync(Declared)).Outcome);
        return await LatestAsync();
    }

    internal async Task<Campaign> LatestAsync() => Assert.IsType<Campaign>(await Campaigns.LatestAsync(1, Token));

    internal async Task<CampaignOutcome> CloseAsync(long campaign) => (await Campaigns.CloseAsync(Curator, campaign, Token)).Outcome;

    /// <summary>The events of the campaigns the chain holds, in order: the campaign, the step, the reason and who acted.</summary>
    internal Task<IReadOnlyList<string>> EventsAsync() => World.Content.Database.FirstColumnAsOwnerAsync(
        "SELECT concat_ws('|', item_id, step, reason, actor_person_id) FROM public.custody_event WHERE item_kind = 'campaign' ORDER BY sequence");

    public ValueTask DisposeAsync() => World.DisposeAsync();
}
