using Core.Persistence.Content;
using Core.Persistence.Tests.Fixtures;
using static Core.Persistence.Tests.Reporting.ReportedWorld;

namespace Core.Persistence.Tests.Reporting;

/// <summary>A report the domain does not hold is read as none.</summary>
[Trait("Category", "Database")]
public sealed class AbsentReportTests
{
    [DatabaseFact]
    public async Task ReportTheDomainDoesNotHoldIsReadAsNone()
    {
        await using var world = await ReportedWorld.CreateAsync();
        _ = await world.ReportAsync(Two);
        var curator = ContentActor.Person(world.People.Curator);
        var token = TestContext.Current.CancellationToken;

        Assert.NotNull(await world.Reports.FindAsync(curator, 1, 1, token));
        Assert.Null(await world.Reports.FindAsync(curator, 1, 2, token));
    }
}
