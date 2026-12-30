using Core.Persistence.Content;
using Core.Persistence.Content.Writing;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>The words of the refusals of the writing of content and the guard of the texts of an item: what is refused names what was refused and nothing is kept half made.</summary>
public sealed class WritingGuardTests
{
    [Fact]
    public void TheRefusalOfABatchThatIsNotOpenTellsWhoeverOperatesThatNothingWasWritten()
    {
        var refused = new BatchNotOpenException();

        Assert.Equal("O lote não está aberto: nenhum conteúdo é gravado nele; nada foi gravado.", refused.Message);
    }

    [Fact]
    public void ATextWithoutTheRawTextIsRefusedByTheRawParameterWhateverIsDeclaredWithIt()
    {
        ItemAccommodation? none = null;
        var refused = Assert.Throws<ArgumentNullException>(() => new NewItemText(null!, none));

        Assert.Equal("raw", refused.ParamName);
    }

    [Fact]
    public void ATextWithItsOccurrencesDecidedButWithoutTheRawTextIsRefusedByTheRawParameter()
    {
        var refused = Assert.Throws<ArgumentNullException>(() => new NewItemText(null!, "ZQXA", []));

        Assert.Equal("raw", refused.ParamName);
    }

    [Theory]
    [InlineData("item")]
    [InlineData("reversal map")]
    [InlineData("pseudonymized item")]
    [InlineData("markers")]
    public async Task AWritingWithoutWhoWritesItIsRefusedByTheWriterParameterBeforeAnythingIsSealed(string writing)
    {
        await using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var writer = new ContentWriter(dataSource, custody.Content);
        var token = TestContext.Current.CancellationToken;
        Func<Task> write = writing switch
        {
            "item" => () => writer.AddItemTextAsync(null!, 1, 1, new NewItemText("zqx", null, []), token),
            "reversal map" => () => writer.AddReversalMapAsync(null!, 1, new NewReversalMap(1, 1, "[]"), token),
            "pseudonymized item" => () => writer.AddPseudonymizedItemsAsync(null!, 1, new(1, [ItemTexts.PseudonymizedItem("zqx", "zqx", "zqx")]), token),
            _ => () => writer.ReserveMarkersAsync(null!, 1, 1, ["ZQXA"], token),
        };

        var refused = await Assert.ThrowsAsync<ArgumentNullException>(write);

        Assert.Equal("writer", refused.ParamName);
    }

    [Fact]
    public async Task AWritingOfAGroupWithoutTheGroupIsRefusedByTheGroupParameter()
    {
        await using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);

        var refused = await Assert.ThrowsAsync<ArgumentNullException>(() => new ContentWriter(dataSource, custody.Content).AddPseudonymizedItemsAsync(
            ContentActor.Person(1), 1, null!, TestContext.Current.CancellationToken));

        Assert.Equal("group", refused.ParamName);
    }

    [Fact]
    public async Task AGroupTellsNoItemFirstThenEachBeforeItIsSealedAndNoneOnceTheDatabaseIsAskedForAConnection()
    {
        await using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        List<int?> told = [];
        NewItemGroup group = new(1, [.. Enumerable.Repeat(ItemTexts.PseudonymizedItem("zqx", "zqx", "zqx"), 3)]) { At = told.Add };

        _ = await Assert.ThrowsAsync<NpgsqlException>(() => new ContentWriter(dataSource, custody.Content).AddPseudonymizedItemsAsync(
            ContentActor.Person(1), 1, group, TestContext.Current.CancellationToken));

        Assert.Equal([null, 0, 1, 2, null], told);
    }

    /// <summary>A database no one answers for.</summary>
    private static NpgsqlDataSource Unreachable() => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
}
