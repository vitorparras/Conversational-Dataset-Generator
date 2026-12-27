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
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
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
}
