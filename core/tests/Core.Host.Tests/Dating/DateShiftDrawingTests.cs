using Core.Export;
using Core.Host.Releasing;
using Core.Host.Tests.Submissions;
using Core.Ingestion.Contracts.Dating;
using Core.Persistence.Content;
using Core.Persistence.Content.Dating;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Core.Tests.Support.Custody;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Core.Host.Tests.Dating;

/// <summary>
/// The draw of the shift of the dates at the start: once for each domain that holds none, never over one that does not open, one alone when two starts draw at once; and what keeps a domain
/// without its shift is told in the log by the domain and the type of the failure, with the server up and the export of that domain refused. The host as it is installed runs it.
/// </summary>
[Trait("Category", "Database")]
public sealed class DateShiftDrawingTests
{
    private const string Rows = "SELECT count(*) FROM content.date_shift";
    private const string Draws = "SELECT count(*) FROM public.custody_event WHERE step = 'date_shift_drawn'";
    private const string LabelOfOne = "deslocamento-datas/1/v1";
    private const string LabelOfTwo = "deslocamento-datas/2/v1";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task StartDrawsOnceForEachDomainAndTheNextKeepsWhatItFinds()
    {
        await using var database = await WithTwoDomainsAsync(LabelOfOne, LabelOfTwo);
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);

        var first = await RunAsync(source, new LabelledKeySource(LabelOfOne, LabelOfTwo));
        var drawn = (await HeldAsync(source, 1), await HeldAsync(source, 2));
        var second = await RunAsync(source, new LabelledKeySource(LabelOfOne, LabelOfTwo));

        Assert.NotNull(drawn.Item1);
        Assert.NotNull(drawn.Item2);
        Assert.Equal(drawn, (await HeldAsync(source, 1), await HeldAsync(source, 2)));
        Assert.Equal((2L, 2L), (await RowsAsync(database), await DrawsAsync(database)));
        Assert.Empty(first.Concat(second));
    }

    [DatabaseFact]
    public async Task TwoStartsAtOnceKeepOneShift()
    {
        await using var database = await WithTwoDomainsAsync(LabelOfOne, LabelOfTwo);
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);

        var lines = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => RunAsync(source, new LabelledKeySource(LabelOfOne, LabelOfTwo))));

        Assert.Equal((2L, 2L), (await RowsAsync(database), await DrawsAsync(database)));
        Assert.Empty(lines.SelectMany(line => line));
    }

    [DatabaseFact]
    public async Task DomainWithoutItsLabelIsToldAndDoesNotHoldTheOthers()
    {
        await using var database = await WithTwoDomainsAsync(LabelOfTwo);
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var key = new LabelledKeySource(LabelOfTwo);

        var line = Assert.Single(await RunAsync(source, key));

        Assert.StartsWith("Error: Deslocamento das datas: a partida não o garantiu no domínio 1, falha ", line, StringComparison.Ordinal);
        Assert.Equal((ShiftStanding.NotDrawn, ShiftStanding.Kept), (await StandingAsync(source, key, 1), await StandingAsync(source, key, 2)));
    }

    [DatabaseFact]
    public async Task BrokenChainLeavesTheDomainWithoutAShiftAndTheServerUp()
    {
        await using var database = await WithTwoDomainsAsync(LabelOfOne, LabelOfTwo);
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        await database.ExecuteAsSuperuserAsync(
            "CREATE FUNCTION public.zqx_broken() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'zqx' USING ERRCODE = 'CE002'; END $$; "
            + "CREATE TRIGGER zqx_broken BEFORE INSERT ON content.date_shift FOR EACH ROW EXECUTE FUNCTION public.zqx_broken()");

        var lines = await RunAsync(source, new LabelledKeySource(LabelOfOne, LabelOfTwo));

        Assert.Equal(2, lines.Count(line => line.Contains("falha CustodyChainBrokenException;", StringComparison.Ordinal)));
        Assert.Equal((2, 0L, 0L), (lines.Count, await RowsAsync(database), await DrawsAsync(database)));
    }

    [DatabaseFact]
    public async Task ShiftThatDoesNotOpenIsToldLostAndNothingIsDrawnOverIt()
    {
        await using var database = await WithTwoDomainsAsync(LabelOfOne, LabelOfTwo);
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        _ = await RunAsync(source, new LabelledKeySource(LabelOfOne, LabelOfTwo));
        var drawn = (await ShiftAsync(source, 1))!;
        var without = new LabelledKeySource(LabelOfTwo);

        var line = Assert.Single(await RunAsync(source, without));

        Assert.StartsWith("Error: Deslocamento das datas: o do domínio 1 está guardado e não abre", line, StringComparison.Ordinal);
        Assert.Empty(ShiftSweep.Showing([line], drawn));
        Assert.Equal((ShiftStanding.Lost, 2L, (int?)drawn.Days), (await StandingAsync(source, without, 1), await RowsAsync(database), await HeldAsync(source, 1)));
    }

    [DatabaseFact]
    public async Task KeyThatIsNotReadIsToldAndDrawsNothing()
    {
        await using var database = await WithTwoDomainsAsync(LabelOfOne, LabelOfTwo);
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var key = new FailingKeySource(MasterKeyFailureKind.Absent);

        var lines = await RunAsync(source, key);

        Assert.Equal("Error: Deslocamento das datas: a chave mestra não foi lida, e nenhum foi sorteado; a próxima partida tenta de novo", Assert.Single(lines));
        Assert.Equal((0L, ShiftStanding.Unread), (await RowsAsync(database), await StandingAsync(source, key, 1)));
    }

    [DatabaseFact]
    public async Task HostAsItIsInstalledDrawsTheShiftOfItsDomain()
    {
        await using var world = await ReversalScreensWorld.StartAsync();
        await world.Submissions.Database.RunAsOwnerAsync($"INSERT INTO public.derivation_label (label) VALUES ('{LabelOfOne}') ON CONFLICT DO NOTHING");
        var address = HostProcess.FreeAddress();
        using var custody = new CustodyFiles();
        var installed = world.Submissions.Installed(address, custody);
        var labels = custody.WriteText("labels-with-shift", string.Concat(ReversalScreensWorld.Labels.Append(LabelOfOne).Select(label => label + "\n")));
        string[] arguments = [.. installed.Arguments.Where(argument => !argument.StartsWith("--MasterKey:LabelsFile=", StringComparison.Ordinal)), $"--MasterKey:LabelsFile={labels}"];
        var before = await RowsAsync(world.Submissions.Database);

        using (await HostProcess.StartAsync(installed with { Arguments = arguments }, address, HostProcess.StartupTimeout, Token))
        {
            var until = DateTimeOffset.UtcNow + Patience;
            while (await RowsAsync(world.Submissions.Database) == before && DateTimeOffset.UtcNow < until)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
            }
        }

        Assert.Equal((0L, 1L, 1L), (before, await RowsAsync(world.Submissions.Database), await DrawsAsync(world.Submissions.Database)));
    }

    [Fact]
    public async Task DatabaseThatDoesNotAnswerIsToldByItsTypeWithTheServerUp()
    {
        await using var gone = NpgsqlDataSource.Create(UnreachableDatabase.ConnectionString);

        var lines = await RunAsync(gone, new FailingKeySource(MasterKeyFailureKind.Absent));

        Assert.Equal("Error: Deslocamento das datas: os domínios não foram lidos, falha NpgsqlException; a próxima partida tenta de novo", Assert.Single(lines));
    }

    [Fact]
    public async Task WithNoDatabaseNothingIsDrawnNorTold() => Assert.Empty(await RunAsync(null, null));

    /// <summary>Runs the service of the root to its end: what it logged.</summary>
    private static async Task<IReadOnlyList<string>> RunAsync(NpgsqlDataSource? source, IMasterKeySource? key)
    {
        using var log = new RecordedLog();
        using var loggers = new LoggerFactory([log]);
        using var service = new DateShiftDrawing(source, key, loggers.CreateLogger<DateShiftDrawing>());
        await service.StartAsync(Token);
        await service.ExecuteTask!.WaitAsync(Patience, Token);
        return log.Lines;
    }

    private static async Task<ScratchDatabase> WithTwoDomainsAsync(params string[] labels)
    {
        var database = await ScratchDatabase.MigratedAsync();
        await database.RunAsOwnerAsync(
            "INSERT INTO public.domain (name) VALUES ('zqx-dominio-1'), ('zqx-dominio-2')",
            $"INSERT INTO public.derivation_label (label) VALUES {string.Join(", ", labels.Select(label => $"('{label}')"))}");
        return database;
    }

    private static Task<ShiftStanding> StandingAsync(NpgsqlDataSource source, IMasterKeySource key, int domain) => new DomainShifts(source, key).OfAsync(domain, Token);

    private static async Task<int?> HeldAsync(NpgsqlDataSource source, int domain) => (await ShiftAsync(source, domain))?.Days;

    private static async Task<DateShift?> ShiftAsync(NpgsqlDataSource source, int domain) =>
        (await new DateShifts(source, SubmissionWorld.SealingOf([LabelOfOne, LabelOfTwo])).ReadAsync(ContentActor.Of(SystemWork.GuaranteeCheck), domain, Token))?.Shift;

    /// <summary>The shifts of every domain, which only the superuser counts together.</summary>
    private static Task<long> RowsAsync(ScratchDatabase database) => CountAsync(database, Rows);

    /// <summary>The events the draws left in the chain.</summary>
    private static Task<long> DrawsAsync(ScratchDatabase database) => CountAsync(database, Draws);

    private static async Task<long> CountAsync(ScratchDatabase database, string statement)
    {
        await using var connection = await Sql.OpenAsync(database.SuperuserConnectionString);
        await using var command = new NpgsqlCommand(statement, connection);
        return (long)(await command.ExecuteScalarAsync(Token))!;
    }

    /// <summary>The synthetic key of the host tests with only the labels given.</summary>
    private sealed class LabelledKeySource(params string[] labels) : IMasterKeySource
    {
        public string Origin => "zqx-test";

        public Task<MasterKeyReading> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(MasterKeyReading.FromBytes(
            SubmissionWorld.KeyBytes(), DerivationLabels.Of(labels), CustodyEpochs.Of(new Dictionary<int, byte[]> { [1] = CustodyFiles.SyntheticEpoch(1) }), Origin));
    }
}
