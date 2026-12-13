using System.Globalization;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>The event of a reading names a grant of the domain of the item read: a grant of the same person in force in another domain does not cover it.</summary>
[Trait("Category", "Database")]
public sealed class ReadUnderGrantOfTheDomainTests
{
    private const string Events = "SELECT count(*) FROM public.custody_event";
    private const string GrantOf = "SELECT id FROM public.domain_grant WHERE person_id = @person AND domain_id = @domain AND revoked_at IS NULL";

    [DatabaseTheory]
    [InlineData(2, CustodyOutcome.WithoutGrant, 0L)]
    [InlineData(1, CustodyOutcome.Appended, 1L)]
    public async Task ReadEventNamesAGrantOfTheDomainOfTheItem(int grantDomain, CustodyOutcome expected, long events)
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx"), TestContext.Current.CancellationToken);
        var grant = Convert.ToInt64(await world.ScalarAsync(GrantOf, ("person", reader), ("domain", grantDomain)), CultureInfo.InvariantCulture);
        var reading = CustodyEvent.Of(CustodyAuthor.Person(reader), new CustodyItem(CustodyItemKind.ItemText, item), CustodyStep.RawTextRead, CustodyReason.ContentRead);

        var recorded = await new CustodyChain(world.DataSource).AppendAsync(reading.UnderGrant(grant), TestContext.Current.CancellationToken);

        Assert.Equal((expected, events), (recorded.Outcome, await world.ScalarAsync(Events)));
    }
}
