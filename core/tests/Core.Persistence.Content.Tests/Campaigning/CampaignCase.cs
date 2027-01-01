using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Core.Agreement;
using Core.Host.Campaigning;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Assigning;
using Core.Persistence.Content.Campaigning;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>A domain with two comments and a document accepted, two people who annotate and no campaign, and the piece of production that opens and closes one.</summary>
internal sealed class CampaignCase : IAsyncDisposable
{
    internal const string Count = "SELECT count(*) FROM content.campaign";

    /// <summary>Makes the one annotation there is one of a trial, from before any campaign, which only the superuser can with the guards of the table set aside.</summary>
    internal const string ToTrial =
        "ALTER TABLE content.annotation DISABLE TRIGGER USER; UPDATE content.annotation SET campaign_id = NULL, recorded_at = '2026-01-01T00:00:00Z'; ALTER TABLE content.annotation ENABLE TRIGGER USER";

    /// <summary>Marks the one message of the item as repeated by itself; the mark needs the occurrence it is of, and neither is written after the batch is accepted.</summary>
    internal const string Replicate =
        "ALTER TABLE content.replication_occurrence DISABLE TRIGGER USER; ALTER TABLE content.replication_mark DISABLE TRIGGER USER; "
        + "INSERT INTO content.replication_occurrence (domain_id, batch_id, item_id, message_position, text_digest, sender_digest, text_length, said_at) "
        + "SELECT t.domain_id, t.batch_id, t.id, 0, repeat('a', 64), repeat('b', 64), 40, now() FROM content.item_text t WHERE t.id = @item; "
        + "INSERT INTO content.replication_mark (domain_id, batch_id, item_id, message_position, first_item_id, first_message_position) "
        + "SELECT t.domain_id, t.batch_id, t.id, 0, t.id, 0 FROM content.item_text t WHERE t.id = @item; "
        + "ALTER TABLE content.replication_occurrence ENABLE TRIGGER USER; ALTER TABLE content.replication_mark ENABLE TRIGGER USER";

    internal static readonly CampaignSetting Setting = new(SeededAnnotations.Version, Suggests: true);

    internal static readonly CampaignDrawing Drawing = CampaignDraws.Drawing;

    private CampaignCase(AssignmentWorld world, IReadOnlyList<long> comments, long document)
    {
        World = world;
        (Comments, Document) = (comments, document);
        Campaigns = new Campaigns(world.Content.DataSource, TimeProvider.System, Drawing);
    }

    internal AssignmentWorld World { get; }

    internal Campaigns Campaigns { get; }

    /// <summary>The items the declaration of the case is about.</summary>
    internal IReadOnlyList<long> Comments { get; }

    /// <summary>The item it is not about.</summary>
    internal long Document { get; }

    internal CampaignAct Curator => new(1, World.Curator);

    /// <summary>A declaration with nothing missing, about the comments, each of them read by both who annotate.</summary>
    internal CampaignDeclaration Declared => new()
    {
        Form = "comment",
        People = [World.First, World.Second],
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

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [SuppressMessage("Reliability", "CA2000", Justification = "The world goes to the case that is returned, which disposes it.")]
    internal static async Task<CampaignCase> CreateAsync()
    {
        var world = await AssignmentWorld.CreateAsync();
        var (_, comments) = await world.MaterialAsync("comment", 2, covered: false);
        var (_, documents) = await world.MaterialAsync("document", 1, covered: false);
        return new CampaignCase(world, comments, documents[0]);
    }

    /// <summary>Assigns the item to the person, if the draw did not, who then annotates it by the piece of production alone, which opens no campaign.</summary>
    internal static async Task<AnnotationOutcome> AnnotateAsync(AssignmentWorld world, long item, long person)
    {
        _ = await world.AssignAsync(item, person);
        return (await RecordAsync(world, SeededAnnotations.Row(1, person, item))).Outcome;
    }

    /// <summary>Records the annotation given, in the campaign open if there is one, by the piece of production alone.</summary>
    internal static async Task<AnnotationResult> RecordAsync(AssignmentWorld world, AnnotationRow row) =>
        await SeededAnnotations.StoreAsync(
            world.Content.DataSource, new Annotations(world.Content.DataSource, TimeProvider.System, Compare), await SeededAnnotations.InOpenCampaignAsync(world.Content.DataSource, row));

    /// <summary>Moves every annotation back in time, which only the superuser can with the guards of the table set aside.</summary>
    internal static Task AgeAsync(AssignmentWorld world, TimeSpan by) => world.Content.AsSuperuserAsync(
        "ALTER TABLE content.annotation DISABLE TRIGGER USER; UPDATE content.annotation SET recorded_at = recorded_at - @by; ALTER TABLE content.annotation ENABLE TRIGGER USER", ("by", by));

    /// <summary>The reading as the measures of the agreement take it.</summary>
    internal static ItemReading ReadingOf(AnnotationReading reading, long? item = null) =>
        new(item, reading.AuthorId.ToString(CultureInfo.InvariantCulture), reading.Categories, reading.Principal, reading.PrincipalDerived, FirstOccurrence: null) { Dimensions = reading.Axes };

    // The rule of the agreement, as the application composes it.
    private static IReadOnlyList<string> Compare(AnnotationReading first, AnnotationReading second, bool categories, bool principal, bool axes) =>
        DivergenceRule.Of(ReadingOf(first), ReadingOf(second), categories, principal, axes);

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
        "SELECT concat_ws('|', item_id, step, reason, actor_person_id) FROM public.custody_event WHERE step IN ('campaign_opened', 'campaign_closed') ORDER BY sequence");

    /// <summary>The code of each item of the first domain, read from the row of the item itself by the first person, who must still have the domain.</summary>
    internal static async Task<IReadOnlyDictionary<long, string>> ItemCodesAsync(AssignmentWorld world)
    {
        var listed = Assert.IsType<string>(await world.Content.OwnerInDomainAsync(1, "SELECT string_agg(id || '=' || code, ',') FROM content.item_text"));
        return listed.Split(',').Select(line => line.Split('=')).ToDictionary(part => long.Parse(part[0], CultureInfo.InvariantCulture), part => part[1]);
    }

    public ValueTask DisposeAsync() => World.DisposeAsync();
}
