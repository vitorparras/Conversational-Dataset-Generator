using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Ingestion;
using Core.Persistence.People;
using Core.Persistence.Tests.Fixtures;
using Npgsql;
using NpgsqlTypes;
using static Core.Persistence.Content.Rerun.RerunRows;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>A stock of one accepted batch, every item of it assigned to two people of an open campaign, with somebody who arbitrates and the curation that lists it.</summary>
internal sealed class DivergentStock : IAsyncDisposable
{
    private const string Reason = "contexto-insuficiente";
    private (long First, long Second, long Arbiter, long Curator) people;

    private DivergentStock()
    {
    }

    internal required BatchesWorld World { get; init; }

    /// <summary>The items, in the order they came in.</summary>
    internal required long[] Items { get; init; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<DivergentStock> CreateAsync(int count)
    {
        var stock = new DivergentStock { World = await IngestionWorld.CreateAsync(), Items = new long[count] };
        try
        {
            await stock.FillAsync();
            return stock;
        }
        catch
        {
            await stock.DisposeAsync();
            throw;
        }
    }

    /// <summary>Records what the first person says of the item in the open campaign, with the category given, or not decided without one; correcting an earlier one when it is given.</summary>
    internal Task<long> FirstReadsAsync(long item, string? category, long? corrects = null) => ReadAsync(people.First, item, category, corrects);

    /// <summary>Records what the second person says of the item, as <see cref="FirstReadsAsync"/> does of the first.</summary>
    internal Task<long> SecondReadsAsync(long item, string? category) => ReadAsync(people.Second, item, category);

    /// <summary>Records what both people say of the item in the open campaign, each with a category or not decided.</summary>
    internal async Task BothReadAsync(long item, string? first, string? second)
    {
        _ = await FirstReadsAsync(item, first);
        _ = await SecondReadsAsync(item, second);
    }

    internal Task DivergeAsync(long item) => BothReadAsync(item, "zqx-cat-a", "zqx-cat-b");

    /// <summary>Resolves the divergence of the item, by one of the two readings or as undecidable.</summary>
    internal async Task ResolveAsync(long item, bool chosen)
    {
        var divergence = (long)(await World.InDomainAsync(IngestionWorld.Domain, "SELECT id FROM content.divergence WHERE item_id = @item", ("item", item)))!;
        var resolution = new DivergenceResolution(IngestionWorld.Domain, people.Arbiter, divergence, chosen ? ResolutionMotive.OtherDoesNotFit : ResolutionMotive.NeitherFits)
        {
            ChosenReading = chosen ? 1 : null,
        };
        Assert.Equal(ResolutionOutcome.Resolved, (await new Divergences(World.DataSource, TimeProvider.System).ResolveAsync(resolution, Token)).Outcome);
    }

    /// <summary>Resolves the divergence of the item by the reading that did not decide.</summary>
    internal async Task ResolveByTheUndecidedAsync(long item)
    {
        var divergences = new Divergences(World.DataSource, TimeProvider.System);
        var divergence = (long)(await World.InDomainAsync(IngestionWorld.Domain, "SELECT id FROM content.divergence WHERE item_id = @item", ("item", item)))!;
        var shown = Assert.IsType<BlindDivergence>(await divergences.ReadAsync(IngestionWorld.Domain, divergence, people.Arbiter, Token));
        var resolution = new DivergenceResolution(IngestionWorld.Domain, people.Arbiter, divergence, ResolutionMotive.OtherDoesNotFit)
        {
            ChosenReading = shown.Readings.Index().Single(reading => reading.Item.UndecidedReason is not null).Index + 1,
        };
        Assert.Equal(ResolutionOutcome.Resolved, (await divergences.ResolveAsync(resolution, Token)).Outcome);
    }

    /// <summary>Closes the campaign and opens another, with every item assigned to the same two people, or to two who never read any of them.</summary>
    internal async Task NextCampaignAsync(bool otherPeople)
    {
        await SeededCampaigns.CloseAsync(World.Database.AppConnectionString, IngestionWorld.Domain);
        if (otherPeople)
        {
            await World.Database.RunAsOwnerAsync(
                [
                    "UPDATE public.person SET function_name = 'Avaliação' WHERE function_name = 'Anotação' AND active",
                    "INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-c', 'Anotação'), ('zqx-anotadora-d', 'Anotação')", .. SeededGrants.FollowingTheRegistry,
                ]);
            people = (await World.PersonAsync("zqx-anotadora-c"), await World.PersonAsync("zqx-anotadora-d"), people.Arbiter, people.Curator);
        }

        await SeededAssignments.EveryoneAsync(World.Database, IngestionWorld.Domain);
    }

    /// <summary>Gives every item of the open campaign to a third person, who has read none of them.</summary>
    internal async Task ThirdPersonAsync()
    {
        await World.Database.RunAsOwnerAsync(["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-e', 'Anotação')", .. SeededGrants.FollowingTheRegistry]);
        await SeededAssignments.EveryoneAsync(World.Database, IngestionWorld.Domain);
    }

    /// <summary>Records what the third person says of the item, as <see cref="FirstReadsAsync"/> does of the first.</summary>
    internal async Task<long> ThirdReadsAsync(long item, string? category) => await ReadAsync(await World.PersonAsync("zqx-anotadora-e"), item, category);

    /// <summary>Whether anybody decided in each item of the last campaign, as the progress of the campaign reads it.</summary>
    internal Task<List<bool>> DecidedAsync() => OfTheLastCampaignAsync(ContentQueries.ReadCampaignStandings, row => row.GetBoolean(4), new Bound("annotation", NpgsqlDbType.Text, PersonFunctions.Annotation));

    /// <summary>The items of the readings of the last campaign the agreement is measured over, one for each reading, in order.</summary>
    internal async Task<long[]> MeasuredAsync() => [.. (await OfTheLastCampaignAsync(ContentQueries.ReadCampaignReadings, row => row.GetInt64(0))).Order()];

    /// <summary>Takes the item from the two people of the open campaign, which still holds it.</summary>
    internal async Task TakeFromBothAsync(long item)
    {
        foreach (var person in new[] { people.First, people.Second })
        {
            Assert.NotEqual(0, await SeededAssignments.TakeAsync(World.DataSource, IngestionWorld.Domain, people.Curator, person, item));
        }
    }

    /// <summary>Has the item come back to the first person in the open campaign, for a second reading.</summary>
    internal async Task ReturnToFirstAsync(long item)
    {
        _ = await World.AsSuperuserAsync(
            "ALTER TABLE content.assignment DISABLE TRIGGER USER; "
            + "INSERT INTO content.assignment (domain_id, person_id, item_id, campaign_id, position, passage, seed) "
            + "SELECT a.domain_id, a.person_id, a.item_id, a.campaign_id, a.position + 1000, 2, a.seed FROM content.assignment a WHERE a.item_id = @item AND a.person_id = @person; "
            + "ALTER TABLE content.assignment ENABLE TRIGGER USER", ("item", item), ("person", people.First));
        Assert.Equal(1L, await World.AsSuperuserAsync("SELECT count(*) FROM content.assignment WHERE item_id = @item AND passage = 2", ("item", item)));
    }

    /// <summary>Leaves the item out of the open campaign, as if it had not been drawn into it.</summary>
    internal async Task LeaveOutAsync(long item)
    {
        foreach (var table in new[] { "assignment", "campaign_item" })
        {
            _ = await World.AsSuperuserAsync(
                $"ALTER TABLE content.{table} DISABLE TRIGGER USER; "
                + $"DELETE FROM content.{table} WHERE item_id = @item AND campaign_id = (SELECT id FROM content.campaign WHERE closed_at IS NULL); "
                + $"ALTER TABLE content.{table} ENABLE TRIGGER USER", ("item", item));
        }

        Assert.Equal(0L, await World.AsSuperuserAsync(
            "SELECT count(*) FROM content.campaign_item i JOIN content.campaign c ON c.id = i.campaign_id AND c.closed_at IS NULL WHERE i.item_id = @item", ("item", item)));
    }

    internal async Task EmptyAsync(long item) =>
        Assert.Equal(EmptyingOutcome.Emptied, (await new ContentEmptier(World.DataSource).EmptyAsync(
            new ItemEmptying(ContentActor.Person(people.Curator), IngestionWorld.Domain, item, EmptyingMotive.ContractRequirement, "PROT-2026/0611"), Token)).Outcome);

    /// <summary>How far each item is, in the order they came in, as the list shows it with no filter.</summary>
    internal async Task<CollectionAnnotation?[]> StatesAsync()
    {
        var rows = (await PageAsync(null)).Rows;
        return [.. Items.Select(item => Assert.Single(rows, row => row.Id == item).Annotation)];
    }

    /// <summary>The items the filter by how far they are leaves, after judging that the row of each says so and that the total counts them.</summary>
    internal async Task<long[]> FilteredAsync(CollectionAnnotation annotation)
    {
        var page = await PageAsync(annotation);
        Assert.All(page.Rows, row => Assert.Equal(annotation, row.Annotation));
        Assert.Equal(page.Rows.Count, page.Totals.Items);
        return [.. page.Rows.Select(row => row.Id).Order()];
    }

    public ValueTask DisposeAsync() => World.DisposeAsync();

    private async Task FillAsync()
    {
        await World.Database.RunAsOwnerAsync(
            ["INSERT INTO public.person (name, function_name) VALUES ('zqx-anotadora-b', 'Anotação'), ('zqx-arbitra', 'Arbitragem')", .. SeededGrants.FollowingTheRegistry]);
        var batch = await IngestionWorld.OpenAsync(World);
        for (var index = 0; index < Items.Length; index++)
        {
            Items[index] = await IngestionWorld.AddPseudonymizedItemAsync(World, batch);
        }

        Assert.Equal(BatchOutcome.Accepted, (await IngestionWorld.AcceptAsync(World, batch)).Outcome);
        await SeededAssignments.EveryoneAsync(World.Database, IngestionWorld.Domain);
        people = (IngestionWorld.Person, await World.PersonAsync("zqx-anotadora-b"), await World.PersonAsync("zqx-arbitra"), await World.PersonAsync("zqx-curator"));
    }

    private async Task<List<T>> OfTheLastCampaignAsync<T>(string query, Func<NpgsqlDataReader, T> read, params Bound[] more)
    {
        var campaign = (long)(await World.InDomainAsync(IngestionWorld.Domain, "SELECT max(id) FROM content.campaign"))!;
        await using var transaction = await ContentTransaction.BeginAsync(World.DataSource, ContentActor.Of(SystemWork.Assignment), IngestionWorld.Domain, Token);
        return await RowsAsync(transaction.AsCustodyScope(), query, [new("campaign", NpgsqlDbType.Bigint, campaign), .. more], read, Token);
    }

    private Task<CollectionPage> PageAsync(CollectionAnnotation? annotation) => new ItemListing(World.DataSource).CountedPageAsync(
        ContentActor.Person(people.Curator), IngestionWorld.Domain, new CollectionFilter { Annotation = annotation }, 1, _ => 1, Token);

    private async Task<long> ReadAsync(long person, long item, string? category, long? corrects = null)
    {
        var decided = SeededAnnotations.Row(IngestionWorld.Domain, person, item, category ?? "zqx-cat-a") with { Corrects = corrects };
        var row = category is not null ? decided : decided with { Categories = null, Principal = null, PrincipalDerived = null, AxisValues = null, UndecidedReason = Reason };
        var written = await new Annotations(World.DataSource, TimeProvider.System, Compared).RecordAsync(await SeededAnnotations.InOpenCampaignAsync(World.DataSource, row), Token);
        Assert.Equal(AnnotationOutcome.Recorded, written.Outcome);
        return written.Id!.Value;
    }

    private static IReadOnlyList<string> Compared(AnnotationReading first, AnnotationReading second, bool categories, bool principal, bool axes) =>
        first.Categories.SequenceEqual(second.Categories) ? [] : ["categories"];
}
