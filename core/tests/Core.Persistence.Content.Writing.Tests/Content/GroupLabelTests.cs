using Core.Persistence.Content;
using Core.Persistence.Content.Writing;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>A group of items of a domain with a label missing is refused before any item is sealed, and so with no item to tell. No connection is opened.</summary>
public sealed class GroupLabelTests
{
    [Theory]
    [InlineData("mapa-reversao/1/v1", "RawText")]
    [InlineData("texto-bruto/1/v1", "ReversalMap")]
    public async Task GroupOfADomainWithoutALabelTellsThatItIsOfNoItem(string held, string missing)
    {
        using var custody = SyntheticCustody.Holding(held);
        await using var source = NpgsqlDataSource.Create("Host=exemplo.invalid");
        var writer = new ContentWriter(source, custody.Content);
        List<int?> told = [];
        var group = new NewItemGroup(1, [PseudonymizedTexts.Holding("PESSOA_00000001")]) { At = told.Add };

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => writer.AddPseudonymizedItemsAsync(ContentActor.Person(1), 1, group, TestContext.Current.CancellationToken));

        Assert.Equal($"No derivation label is loaded for the purpose {missing} and the domain 1.", refused.Message);
        Assert.Equal([null], told);
    }
}
