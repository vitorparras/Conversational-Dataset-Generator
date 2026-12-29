using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Core.Persistence.Tests.Fixtures;
using static Core.Persistence.Tests.Reporting.ReportedWorld;

namespace Core.Persistence.Tests.Reporting;

/// <summary>Nobody decides their own report, neither to confirm nor to reject it: who annotated and curates the domain since then leaves it to someone else of the curation.</summary>
[Trait("Category", "Database")]
public sealed class OwnReportTests
{
    private const string Marker = "PESSOA_90000001";
    private const string ByAnother = "CE007:personal_data_report_decided_by_another";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task WhoMadeTheReportNeitherConfirmsNorRejectsIt()
    {
        await using var world = await OfTwoAsync();
        var (reporter, before) = (world.People.First, await world.EverythingAsync());

        ItemDecisionOutcome[] ofTheItem =
        [
            await world.DecideAsync(reporter, Confirmed(Marker, 1), Rejected(2)), await world.DecideAsync(reporter, Rejected(1), Confirmed(Marker, 2))
        ];
        var rejected = await world.Reports.RejectAsync(reporter, 1, 1, Token);

        Assert.Equal([ItemDecisionOutcome.OwnReport, ItemDecisionOutcome.OwnReport], ofTheItem);
        Assert.Equal(ReportDecisionOutcome.OwnReport, rejected);
        Assert.Equal(before, await world.EverythingAsync());
    }

    [DatabaseFact]
    public async Task DatabaseRefusesTheDecisionOfWhoMadeTheReport()
    {
        await using var world = await OfTwoAsync();
        var reporter = world.People.First;

        var confirming = await world.People.RefusalAsync(ContentActor.Person(reporter), $"UPDATE content.personal_data_report SET state = 'confirmed', decided_by = {reporter} WHERE id = 1");
        var rejecting = await world.People.RefusalAsync(ContentActor.Person(reporter), $"UPDATE content.personal_data_report SET state = 'rejected', decided_by = {reporter} WHERE id = 1");

        Assert.Equal((ByAnother, ByAnother), (confirming, rejecting));
        Assert.Equal("open,open", await world.StatesAsync());
    }

    [DatabaseFact]
    public async Task SomeoneElseOfTheCurationDecidesIt()
    {
        await using var world = await OfTwoAsync();

        var ofAnother = await world.Reports.RejectAsync(world.People.First, 1, 2, Token);
        var own = await world.DecideAsync(Confirmed(Marker, 1));

        Assert.Equal((ReportDecisionOutcome.Decided, ItemDecisionOutcome.Decided), (ofAnother, own));
        Assert.Equal("confirmed,rejected", await world.StatesAsync());
    }

    /// <summary>A report of the first person and one of the second, and the first curates the domain from then on.</summary>
    private static async Task<ReportedWorld> OfTwoAsync()
    {
        var world = await CreateAsync();
        Assert.Equal(ReportOutcome.Recorded, await world.ReportAsync(One));
        Assert.Equal(ReportOutcome.Recorded, await world.ReportAsync(world.People.Second, ReportMotive.Name, Two));
        await SeededGrants.ChangeAsync(world.People.Content.Database, world.People.First, "zqx-domain-a", "Curadoria do acervo");
        return world;
    }
}
