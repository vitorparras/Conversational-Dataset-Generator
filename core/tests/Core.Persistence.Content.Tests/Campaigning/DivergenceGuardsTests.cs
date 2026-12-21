using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Arbitrating;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What the database itself refuses of a divergence and of its resolution, whoever asks, and who reaches them.</summary>
[Trait("Category", "Database")]
public sealed class DivergenceGuardsTests
{
    private const string Assigning = "SELECT set_config('app.actor', 'system:assignment', true)";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseTheory]
    [InlineData("UPDATE content.divergence SET differs = 'principal'")]
    [InlineData("DELETE FROM content.divergence")]
    [InlineData("TRUNCATE content.divergence CASCADE")]
    [InlineData("UPDATE content.resolution SET motive = 'definition_ambiguous'")]
    [InlineData("DELETE FROM content.resolution")]
    [InlineData("TRUNCATE content.resolution")]
    public async Task WhatWasWrittenNeverChanges(string statement)
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await ready.DivergeAsync();
        Assert.Equal(ResolutionOutcome.Resolved, await ready.ResolveAsync(divergence, ResolutionMotive.Other, first));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => ready.World.Content.AsSuperuserInDomainAsync(1, statement));

        Assert.Equal("CE006", refused.SqlState);
    }

    [DatabaseFact]
    public async Task DivergenceIsRefusedWithoutItsEvent()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var first = await ready.ReadAsync(ready.Item, ready.World.First);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => OpenAsync(ready, first, ready.Item));

        Assert.Equal("CE005", refused.SqlState);
    }

    [DatabaseFact]
    public async Task DivergenceWithTheReadingOfAnotherItemIsRefused()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var elsewhere = await ready.ReadAsync(ready.Other, ready.World.First);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => OpenAsync(ready, elsewhere, ready.Item));

        Assert.Equal("divergence_of_the_two_readings", refused.ConstraintName);
    }

    [DatabaseFact]
    public async Task DivergenceIsRefusedAfterTheSecondReadingWasWritten()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, second) = (await ready.ReadAsync(ready.Item, ready.World.First), await ready.ReadAsync(ready.Item, ready.World.Second));

        var refusal = await ready.World.RefusalAsync(ContentActor.Of(SystemWork.Assignment), Opening(ready, first, second));

        Assert.Equal("CE007:divergence_of_the_two_readings", refusal);
    }

    [DatabaseFact]
    public async Task ResolutionIsRefusedWithoutItsEventOrByAnotherOrOfAnotherReading()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, second, divergence) = await ready.DivergeAsync();
        var elsewhere = await ready.ReadAsync(ready.Other, ready.World.First);
        var (arbiter, curator) = (ready.World.Arbiter, ready.World.Curator);

        var refusals = new[]
        {
            await ready.World.RefusalAsync(ContentActor.Person(arbiter), Resolving(divergence, first, second, arbiter)),
            await ready.World.RefusalAsync(ContentActor.Person(curator), Resolving(divergence, first, second, curator)),
            await ready.World.RefusalAsync(ContentActor.Person(curator), Resolving(divergence, first, second, arbiter)),
            await ready.World.RefusalAsync(ContentActor.Person(arbiter), Resolving(divergence, first, elsewhere, arbiter)),
            await ready.World.RefusalAsync(ContentActor.Person(arbiter), Resolving(divergence, first, first, arbiter)),
        };

        Assert.Equal(
            ["CE005:", "CE007:resolution_by_the_arbitration", "CE007:resolution_by_the_arbitration", "CE007:resolution_of_the_two_readings", "CE007:resolution_of_the_two_readings"], refusals);
    }

    [DatabaseFact]
    public async Task OnlyWhoArbitratesReachesTheDivergenceAndOnlyWhoWroteItTheResolution()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        var (first, _, divergence) = await ready.DivergeAsync();
        Assert.Equal(ResolutionOutcome.Resolved, await ready.ResolveAsync(divergence, ResolutionMotive.Other, first));

        const string Reached = "SELECT (SELECT count(*) FROM content.divergence) || ',' || (SELECT count(*) FROM content.resolution)";
        var reached = new List<object?>();
        foreach (var person in new[] { ready.World.First, ready.World.Curator, ready.World.Arbiter })
        {
            reached.Add(await ready.World.AsAsync(ContentActor.Person(person), Reached));
        }

        Assert.Equal(["0,0", "0,0", "1,1"], reached);
    }

    /// <summary>Writes the reading of the item by the second person and a divergence from the first given, in one transaction, with no event of the divergence.</summary>
    private static async Task OpenAsync(DivergenceCase ready, long first, long item)
    {
        await using var transaction = await ContentTransaction.BeginAsync(ready.World.Content.DataSource, ContentActor.Person(ready.World.Second), 1, Token);
        var second = await SeededAnnotations.WriteAsync(transaction, 1, ready.World.Second, item, DivergenceCase.CategoryB);
        await using var acting = transaction.CreateCommand(Assigning);
        _ = await acting.ExecuteNonQueryAsync(Token);
        await using var opening = transaction.CreateCommand(Opening(ready, first, second));
        _ = await opening.ExecuteNonQueryAsync(Token);
        await transaction.CommitAsync(Token);
    }

    private static string Opening(DivergenceCase ready, long first, long second) => string.Create(
        CultureInfo.InvariantCulture,
        $"INSERT INTO content.divergence (domain_id, campaign_id, item_id, first_annotation_id, second_annotation_id, differs) VALUES (1, {ready.Campaign.Id}, {ready.Item}, {first}, {second}, 'categories')");

    private static string Resolving(long divergence, long chosen, long refused, long person) => string.Create(
        CultureInfo.InvariantCulture,
        $"INSERT INTO content.resolution (domain_id, divergence_id, chosen_annotation_id, refused_annotation_id, motive, arbitrated_by) VALUES (1, {divergence}, {chosen}, {refused}, 'other', {person})");
}
