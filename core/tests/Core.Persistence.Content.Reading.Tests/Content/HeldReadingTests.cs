using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>The reading of a held item opens its text only under the hold it names: an item anybody else reads is not found by it.</summary>
[Trait("Category", "Database")]
public sealed class HeldReadingTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    [DatabaseFact]
    public async Task AnItemNoRerunHoldsIsNotFoundByTheReadingOfAHeldOne()
    {
        await using var world = await ContentWorld.CreateAsync();
        var token = TestContext.Current.CancellationToken;
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("bruto sintetico zqx", "sanitizado sintetico zqx"), token);

        var held = await world.Reader.ReadHeldSanitizedAsync(1, item, entry: 1, Now.AddMinutes(5), Now, token);
        var plain = await world.Reader.ReadAsync(new ContentRead(world.Actor, ContentColumns.SanitizedText, 1, item), token);

        Assert.Equal((ContentReadOutcome.NotFound, ContentReadOutcome.Read), (held.Outcome, plain.Outcome));
    }
}
