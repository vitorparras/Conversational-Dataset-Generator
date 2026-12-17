using Core.Persistence.Content;
using Core.Persistence.Content.Reporting;
using Npgsql;

namespace Core.Persistence.Tests.Reporting;

/// <summary>What is missing on the way into the reports of personal data is refused by name, before any connection opens, and so is a name the database does not write.</summary>
public sealed class ReportGuardTests
{
    [Fact]
    public async Task WhatIsMissingIsRefusedByName()
    {
        using var dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");

        Assert.Equal(
            ["dataSource", "time", "dataSource", "time", "request", "page"],
            [
                Assert.Throws<ArgumentNullException>(() => new ItemReports(null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ItemReports(dataSource, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new PersonalDataReports(null!, TimeProvider.System)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new PersonalDataReports(dataSource, null!)).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(
                    () => new PersonalDataReports(dataSource, TimeProvider.System).RecordAsync(null!, TestContext.Current.CancellationToken))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(
                    () => new PersonalDataReports(dataSource, TimeProvider.System).PageAsync(ContentActor.Person(1), 1, null!, TestContext.Current.CancellationToken))).ParamName,
            ]);
    }

    [Fact]
    public void StateThatTheDatabaseDoesNotWriteIsRefused() => Assert.Throws<InvalidOperationException>(() => ReportNames.StateOf("zqx"));
}
