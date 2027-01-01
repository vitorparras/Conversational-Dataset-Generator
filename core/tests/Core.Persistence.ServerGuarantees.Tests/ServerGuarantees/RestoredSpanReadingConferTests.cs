using Core.Persistence.Custody.Verification;
using Core.Persistence.ServerGuarantees.Restore;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The load of a restore confers the readings by spans with the events the chain has of them, and names the table that does not confer, never a value; a span of before there were readings stays as it
/// was, and comes back.
/// </summary>
[Trait("Category", "Database")]
public sealed class RestoredSpanReadingConferTests(RestoredSpanReadingSource source) : IClassFixture<RestoredSpanReadingSource>
{
    private const string Reading = "content.span_reading";

    // The second row of the copy is the reading that found nothing, which no span names.
    [DatabaseFact]
    public async Task ReadingWithAnotherPersonIsRefusedNamingTheTable()
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => RestoredCampaignConferTests.Change(copy, Reading, 1, 1, """{"author_id":2}"""));

        RestoredExportConferTests.AssertRefused(Reading, refused);
    }

    [DatabaseFact]
    public async Task ReadingWithoutItsEventIsRefusedNamingTheTable()
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy =>
        {
            copy.Rewrite(Reading, rows => rows.Prepend(rows[1].DeepClone()));
            RestoredCampaignConferTests.Change(copy, Reading, 0, 1, """{"id":99}""");
        });

        RestoredExportConferTests.AssertRefused(Reading, refused);
    }

    [DatabaseFact]
    public async Task EventWithoutItsReadingIsRefusedNamingTheTable()
    {
        var refused = await RestoredExportConferTests.LoadedAsync(source.World, copy => copy.Rewrite(Reading, rows => rows.Where((_, at) => at != 1)));

        RestoredExportConferTests.AssertRefused(Reading, refused);
    }

    [DatabaseFact]
    public async Task SpanOfBeforeTheReadingsStaysWithNoneAndComesBackWithTheOthers()
    {
        const string Spans = "SELECT string_agg(concat_ws(':', id, coalesce(reading_id::text, 'nenhuma')), ',' ORDER BY id) FROM content.annotation";
        Assert.Equal("1:nenhuma,2:1", await FidelityWorld.InSystemScopeAsync(source.World.DataSource, 1, Spans));
        Assert.True((await new CustodyVerifier(source.World.DataSource, TimeProvider.System).VerifyAsync(TestContext.Current.CancellationToken)).Passed);

        var (result, window) = await RestoredExportConferTests.LoadedAsync(source.World, _ => { });

        Assert.Equal((RestoreOutcome.Restored, string.Empty, "closed:true,opened:-|1"), (result.Outcome, result.Detail, window));
    }
}
