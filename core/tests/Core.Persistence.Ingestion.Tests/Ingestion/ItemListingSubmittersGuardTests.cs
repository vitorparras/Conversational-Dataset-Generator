using Core.Persistence.Content;
using Core.Persistence.Ingestion;
using Npgsql;

namespace Core.Persistence.Tests.Ingestion;

/// <summary>The submitters of a domain are asked for by someone and in a domain, and what is missing is named.</summary>
public sealed class ItemListingSubmittersGuardTests
{
    [Fact]
    public async Task ReaderMissingOrDomainOutOfRangeIsRefusedByName()
    {
        await using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
        var listing = new ItemListing(dataSource);
        var token = TestContext.Current.CancellationToken;

        var nobody = await Assert.ThrowsAsync<ArgumentNullException>(() => listing.SubmittersAsync(null!, 1, token));
        var nowhere = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => listing.SubmittersAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 0, token));

        Assert.Equal(("actor", "domainId"), (nobody.ParamName, nowhere.ParamName));
    }
}
