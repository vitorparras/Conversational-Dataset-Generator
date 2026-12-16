using Core.Persistence.Content;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>How the database holds protected content: under the label of the purpose and the domain. That a copy shows none of it is proved by <see cref="OpaqueStorageTests"/>.</summary>
[Trait("Category", "Database")]
public sealed class ProtectedContentStorageTests
{
    private const string Raw = "texto bruto sintetico zqx";
    private const string Sanitized = "texto sanitizado sintetico zqx";
    private const string Entries = "mapa de reversao sintetico zqx";

    [DatabaseFact]
    public async Task RawAndSanitizedTextAreStoredUnderTheSameLabelOfTheDomain()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(2, ItemTexts.Of(Raw, Sanitized), TestContext.Current.CancellationToken);

        var labels = new[]
        {
            EnvelopeCipher.LabelOf(await world.StoredAsync(2, ContentQueries.ReadRawText, item)),
            EnvelopeCipher.LabelOf(await world.StoredAsync(2, ContentQueries.ReadSanitizedText, item)),
        };

        Assert.Equal(["texto-bruto/2/v1", "texto-bruto/2/v1"], labels);
    }

    [DatabaseFact]
    public async Task MapIsStoredUnderTheLabelOfItsOwnPurpose()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);
        var map = await world.Writer.AddReversalMapAsync(1, item, Entries, TestContext.Current.CancellationToken);

        var stored = await world.StoredAsync(1, ContentQueries.ReadReversalEntries, map);

        Assert.Equal("mapa-reversao/1/v1", EnvelopeCipher.LabelOf(stored));
    }

    [DatabaseFact]
    public async Task ItemWithoutSanitizedOrPseudonymizedTextKeepsNothingInThoseColumns()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);

        var empty = await world.InDomainAsync(1, "SELECT sanitized_text IS NULL AND pseudonymized_text IS NULL FROM content.item_text WHERE id = @id", ("id", item));

        Assert.True((bool)empty!);
    }

    [DatabaseFact]
    public async Task MapOfAnItemOfAnotherDomainIsRefusedByTheDatabase()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of(Raw), TestContext.Current.CancellationToken);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => world.Writer.AddReversalMapAsync(2, item, Entries, TestContext.Current.CancellationToken));

        Assert.True(refused.ConstraintName is "reversal_map_item_fkey" or "reversal_map_item_batch_fkey", $"The refusal came from {refused.ConstraintName}.");
    }

    [Fact]
    public async Task WritingWithNothingToWriteIsRefusedBeforeAnyConnectionOpens()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        using var custody = SyntheticCustody.Holding("texto-bruto/1/v1", "mapa-reversao/1/v1");
        var writer = new ContentWriter(dataSource, custody.Content).As(ContentActor.Of(SystemWork.GuaranteeCheck));

        Assert.Equal(
            ["item", "map", "map.Entries", "markers"],
            [
                (await Assert.ThrowsAsync<ArgumentNullException>(() => writer.AddItemTextAsync(1, 1, null!, TestContext.Current.CancellationToken))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => writer.AddReversalMapAsync(1, null!, TestContext.Current.CancellationToken))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => writer.AddReversalMapAsync(1, new NewReversalMap(1, 1, null!), TestContext.Current.CancellationToken))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => writer.ReserveMarkersAsync(1, 1, null!, TestContext.Current.CancellationToken))).ParamName,
            ]);
    }
}
