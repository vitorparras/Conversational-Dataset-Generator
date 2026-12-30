using Core.Persistence.Content;
using Core.Persistence.ServerGuarantees;

namespace Core.Persistence.Tests.ServerGuarantees;

/// <summary>
/// The audit lines of the server's csvlog are read for an interval with the role, the class, the command and the object,
/// never the statement; what cannot be read is an error and not a line left out.
/// </summary>
public sealed class ServerAuditLogTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ServerLogFolder folder = new();

    [Fact]
    public async Task LineInTheIntervalIsReadWithTheRoleTheClassTheCommandAndTheObject()
    {
        _ = folder.Write("postgresql-a.csv", Noon, ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person"));

        var entries = await ReadAsync(Noon, Noon.AddHours(1));

        var entry = Assert.Single(entries);
        Assert.Equal(new ServerAuditEntry(Noon.AddMinutes(1), "app", "cdg", "WRITE", "INSERT", "TABLE", "public.person"), entry);
    }

    [Fact]
    public async Task IntervalIncludesTheStartAndExcludesTheEnd()
    {
        _ = folder.Write(
            "postgresql-a.csv",
            Noon.AddHours(2),
            ServerLogFolder.AuditLine(Noon.AddSeconds(-1), "app", "INSERT", "public.person"),
            ServerLogFolder.AuditLine(Noon, "app", "UPDATE", "public.person"),
            ServerLogFolder.AuditLine(Noon.AddHours(1), "app", "DELETE", "public.person"));

        var entries = await ReadAsync(Noon, Noon.AddHours(1));

        Assert.Equal(["UPDATE"], entries.Select(entry => entry.Command));
    }

    [Fact]
    public async Task StatementWithCommasQuotesAndLineBreaksIsNeitherKeptNorBreaksTheLine()
    {
        var statement = "/* zqx-tag */ INSERT INTO public.person (name) VALUES ('a,\"b\"\nc')";
        _ = folder.Write("postgresql-a.csv", Noon, ServerLogFolder.AuditLine(Noon, "app", "INSERT", "public.person", statement));

        var entry = Assert.Single(await ReadAsync(Noon.AddSeconds(-1), Noon.AddSeconds(1)));

        Assert.Equal("INSERT", entry.Command);
        Assert.DoesNotContain("zqx-tag", entry.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SELECT", nameof(ContentQueries.ReadExportStructure), true)]
    [InlineData("SELECT", nameof(ContentQueries.ReadRawText), false)]
    [InlineData("UPDATE", nameof(ContentQueries.RewrapItemKey), false)]
    public async Task OnlyAReadByAQueryThatOpensNoTextIsMarkedAsFreeOfText(string command, string query, bool free)
    {
        _ = folder.Write("postgresql-a.csv", Noon, ServerLogFolder.AuditLine(Noon, "app", command, "content.item_text", TextFreeReadsTests.Logged(ContentQueries.All[query])));

        var entry = Assert.Single(await ReadAsync(Noon, Noon.AddHours(1)));

        Assert.Equal(free, entry.TextFree);
    }

    [Theory]
    [InlineData("PREPARE", "PREPARE reading AS {1}; {0}")]
    [InlineData("two statements", "{0}; {1}; {0}")]
    public async Task ReadThatOpensATextAmongOthersThatDoNotIsNotMarkedAsFreeOfText(string form, string shape)
    {
        var statement = shape
            .Replace("{0}", TextFreeReadsTests.Logged(ContentQueries.ReadExportStructure), StringComparison.Ordinal)
            .Replace("{1}", TextFreeReadsTests.Logged(ContentQueries.ReadRawText), StringComparison.Ordinal);
        _ = folder.Write("postgresql-a.csv", Noon, ServerLogFolder.AuditLine(Noon, "app", "SELECT", "content.item_text", statement));

        var entry = Assert.Single(await ReadAsync(Noon, Noon.AddHours(1)));

        Assert.False(entry.TextFree, form);
    }

    [Fact]
    public async Task LineThatEndsBeforeTheStatementIsNotMarkedAsFreeOfText()
    {
        var line = ServerLogFolder.AuditLine(Noon, "app", "SELECT", "content.item_text").Replace(",SELECT 1,<not logged>", string.Empty, StringComparison.Ordinal);
        _ = folder.Write("postgresql-a.csv", Noon, line);

        var entry = Assert.Single(await ReadAsync(Noon, Noon.AddHours(1)));

        Assert.Equal(("content.item_text", false), (entry.ObjectName, entry.TextFree));
    }

    [Fact]
    public async Task LineThatNamesNoObjectHasNoneAndLinesThatAreNotAuditAreLeftOut()
    {
        var other = ServerLogFolder.AuditLine(Noon, "app", "INSERT", null).Replace("AUDIT: SESSION,1,1,WRITE,INSERT,,,SELECT 1,<not logged>", "connection authorized", StringComparison.Ordinal);
        _ = folder.Write("postgresql-a.csv", Noon, other, ServerLogFolder.AuditLine(Noon, "app", "TRUNCATE TABLE", null));

        var entry = Assert.Single(await ReadAsync(Noon, Noon.AddHours(1)));

        Assert.Equal(("TRUNCATE TABLE", null, null), (entry.Command, entry.ObjectType, entry.ObjectName));
    }

    [Fact]
    public async Task FilesAreReadOldestNameFirstAndAFileThatStoppedBeforeTheIntervalIsNotOpened()
    {
        _ = folder.Write("postgresql-2.csv", Noon.AddHours(3), ServerLogFolder.AuditLine(Noon.AddMinutes(30), "app", "UPDATE", "public.person"));
        _ = folder.Write("postgresql-1.csv", Noon.AddHours(3), ServerLogFolder.AuditLine(Noon.AddMinutes(10), "app", "INSERT", "public.person"));
        _ = folder.Write("postgresql-0.csv", Noon.AddHours(-3), "this file ended before the interval and is not even a csvlog,,,,,,,,,,,,,,,,");

        var entries = await ReadAsync(Noon, Noon.AddHours(1));

        Assert.Equal(["INSERT", "UPDATE"], entries.Select(entry => entry.Command));
    }

    [Fact]
    public async Task LineWhoseTimeIsNotInUtcIsAnErrorAndNotALineLeftOut()
    {
        var line = ServerLogFolder.AuditLine(Noon, "app", "INSERT", "public.person").Replace(" UTC,", " -03,", StringComparison.Ordinal);
        _ = folder.Write("postgresql-a.csv", Noon, line);

        _ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(Noon, Noon.AddHours(1)));
    }

    [Fact]
    public async Task AuditLineWithFewerPartsThanPgauditWritesIsAnError()
    {
        var whole = "AUDIT: SESSION,1,1,WRITE,INSERT,TABLE,public.person,SELECT 1,<not logged>";
        var line = ServerLogFolder.AuditLine(Noon, "app", "INSERT", "public.person").Replace(whole, "AUDIT: SESSION,1,1", StringComparison.Ordinal);
        _ = folder.Write("postgresql-a.csv", Noon, line);

        _ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(Noon, Noon.AddHours(1)));
    }

    [Fact]
    public async Task ReadingStopsAtTheLimitAndKeepsTheOldestLines()
    {
        _ = folder.Write(
            "postgresql-a.csv",
            Noon.AddHours(2),
            ServerLogFolder.AuditLine(Noon.AddSeconds(1), "app", "INSERT", "public.person"),
            ServerLogFolder.AuditLine(Noon.AddSeconds(2), "app", "UPDATE", "public.person"),
            ServerLogFolder.AuditLine(Noon.AddSeconds(3), "app", "DELETE", "public.person"));

        var reading = await new ServerAuditLog(folder.Path).ReadAsync(Noon, Noon.AddHours(1), 2, TestContext.Current.CancellationToken);

        Assert.Equal(["INSERT", "UPDATE"], reading.Entries.Select(entry => entry.Command));
    }

    [Fact]
    public async Task FileAfterTheIntervalIsNotOpenedOnceALineLaterThanTheIntervalHasBeenSeen()
    {
        var unreadable = ServerLogFolder.AuditLine(Noon.AddHours(5), "app", "INSERT", null).Replace("WRITE,INSERT", "WRITE", StringComparison.Ordinal);
        _ = folder.Write(
            "postgresql-a.csv",
            Noon.AddHours(3),
            ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person"),
            ServerLogFolder.AuditLine(Noon.AddHours(2), "app", "UPDATE", "public.person"));
        _ = folder.Write("postgresql-b.csv", Noon.AddHours(6), unreadable);

        var entries = await ReadAsync(Noon, Noon.AddHours(1));

        Assert.Equal(["INSERT"], entries.Select(entry => entry.Command));
    }

    [Fact]
    public async Task LastLineStillBeingWrittenInTheNewestFileIsLeftForTheNextReadingAndTakenWholeThen()
    {
        var first = ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person");
        var second = ServerLogFolder.AuditLine(Noon.AddMinutes(2), "app", "UPDATE", "public.person");
        var file = folder.Write("postgresql-a.csv", Noon, first);
        var cut = second.IndexOf("public.person", StringComparison.Ordinal) + "public.pe".Length;
        await File.AppendAllTextAsync(file, second[..cut], TestContext.Current.CancellationToken);

        var before = await ReadAsync(Noon, Noon.AddHours(1));
        await File.AppendAllTextAsync(file, second[cut..] + "\n", TestContext.Current.CancellationToken);
        var after = await ReadAsync(Noon, Noon.AddHours(1));

        Assert.Equal(["INSERT"], before.Select(entry => entry.Command));
        Assert.Equal([("INSERT", "public.person"), ("UPDATE", "public.person")], after.Select(entry => (entry.Command, entry.ObjectName)));
    }

    [Fact]
    public async Task LastLineCutBeforeItsAuditPartsAreWrittenIsNotAnErrorInTheNewestFile()
    {
        var whole = ServerLogFolder.AuditLine(Noon.AddMinutes(2), "app", "UPDATE", "public.person");
        var file = folder.Write("postgresql-a.csv", Noon, ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person"));
        await File.AppendAllTextAsync(file, whole[..(whole.IndexOf("AUDIT: SESSION,1,1", StringComparison.Ordinal) + "AUDIT: SESSION,1,1".Length)], TestContext.Current.CancellationToken);

        var entries = await ReadAsync(Noon, Noon.AddHours(1));

        Assert.Equal(["INSERT"], entries.Select(entry => entry.Command));
    }

    [Fact]
    public async Task UnreadableLineInTheMiddleIsStillAnErrorEvenWithACutLineAtTheEnd()
    {
        var bad = ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person").Replace(" UTC,", " -03,", StringComparison.Ordinal);
        var good = ServerLogFolder.AuditLine(Noon.AddMinutes(2), "app", "UPDATE", "public.person");
        var file = folder.Write("postgresql-a.csv", Noon, bad, good);
        await File.AppendAllTextAsync(file, good[..20], TestContext.Current.CancellationToken);

        _ = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(Noon, Noon.AddHours(1)));
    }

    [Fact]
    public async Task CutLineAtTheEndOfAClosedFileIsNeitherAnEntryNorAnErrorAndTheFileIsNamed()
    {
        var older = folder.Write("postgresql-a.csv", Noon.AddMinutes(5), ServerLogFolder.AuditLine(Noon, "app", "DELETE", "public.person"));
        await File.AppendAllTextAsync(older, CutAfterTheAuditPrefix(ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person")), TestContext.Current.CancellationToken);
        _ = folder.Write("postgresql-b.csv", Noon.AddMinutes(6), ServerLogFolder.AuditLine(Noon.AddMinutes(2), "app", "UPDATE", "public.person"));

        var reading = await ReadingAsync(Noon, Noon.AddHours(1));

        Assert.Equal(["DELETE", "UPDATE"], reading.Entries.Select(entry => entry.Command));
        Assert.Equal(["postgresql-a.csv"], reading.CutOffFiles);
    }

    [Fact]
    public async Task CutLineThatReadsAsAWholeEntryButHasNoLineBreakIsStillLeftOutOfAClosedFile()
    {
        var older = folder.Write("postgresql-a.csv", Noon.AddMinutes(5), ServerLogFolder.AuditLine(Noon, "app", "DELETE", "public.person"));
        var whole = ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person");
        await File.AppendAllTextAsync(older, whole.TrimEnd('\r', '\n'), TestContext.Current.CancellationToken);
        _ = folder.Write("postgresql-b.csv", Noon.AddMinutes(6), ServerLogFolder.AuditLine(Noon.AddMinutes(2), "app", "UPDATE", "public.person"));

        var reading = await ReadingAsync(Noon, Noon.AddHours(1));

        Assert.Equal(["DELETE", "UPDATE"], reading.Entries.Select(entry => entry.Command));
        Assert.Equal(["postgresql-a.csv"], reading.CutOffFiles);
    }

    [Fact]
    public async Task CutLineAtTheEndOfTheNewestFileIsNoNoticeAndTheNextReadingTakesItWhole()
    {
        var first = ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person");
        var second = ServerLogFolder.AuditLine(Noon.AddMinutes(2), "app", "UPDATE", "public.person");
        var file = folder.Write("postgresql-a.csv", Noon, first);
        await File.AppendAllTextAsync(file, second[..(second.Length / 2)], TestContext.Current.CancellationToken);

        var before = await ReadingAsync(Noon, Noon.AddHours(1));
        await File.AppendAllTextAsync(file, second[(second.Length / 2)..] + "\n", TestContext.Current.CancellationToken);
        var after = await ReadingAsync(Noon, Noon.AddHours(1));

        Assert.Equal(["INSERT"], before.Entries.Select(entry => entry.Command));
        Assert.Empty(before.CutOffFiles);
        Assert.Equal(["INSERT", "UPDATE"], after.Entries.Select(entry => entry.Command));
        Assert.Empty(after.CutOffFiles);
    }

    [Fact]
    public async Task EveryClosedFileCutShortIsNamedAndAWholeOneIsNot()
    {
        var cutA = folder.Write("postgresql-a.csv", Noon.AddMinutes(5), ServerLogFolder.AuditLine(Noon, "app", "DELETE", "public.person"));
        _ = folder.Write("postgresql-b.csv", Noon.AddMinutes(7), ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "UPDATE", "public.person"));
        var cutC = folder.Write("postgresql-c.csv", Noon.AddMinutes(9), ServerLogFolder.AuditLine(Noon.AddMinutes(3), "app", "INSERT", "public.person"));
        _ = folder.Write("postgresql-d.csv", Noon.AddMinutes(11), ServerLogFolder.AuditLine(Noon.AddMinutes(4), "app", "TRUNCATE TABLE", null));
        await File.AppendAllTextAsync(cutA, CutAfterTheAuditPrefix(ServerLogFolder.AuditLine(Noon.AddMinutes(2), "app", "INSERT", "public.person")), TestContext.Current.CancellationToken);
        await File.AppendAllTextAsync(cutC, CutAfterTheAuditPrefix(ServerLogFolder.AuditLine(Noon.AddMinutes(5), "app", "INSERT", "public.person")), TestContext.Current.CancellationToken);

        var reading = await ReadingAsync(Noon, Noon.AddHours(1));

        Assert.Equal(["postgresql-a.csv", "postgresql-c.csv"], reading.CutOffFiles);
        Assert.Equal(["DELETE", "UPDATE", "INSERT", "TRUNCATE TABLE"], reading.Entries.Select(entry => entry.Command));
    }

    [Fact]
    public async Task UnreadableLineInTheMiddleOfAClosedFileIsStillAnErrorThatNamesItEvenWithACutLineAtTheEnd()
    {
        var bad = ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person").Replace(" UTC,", " -03,", StringComparison.Ordinal);
        var closed = folder.Write("postgresql-a.csv", Noon.AddMinutes(5), bad, ServerLogFolder.AuditLine(Noon.AddMinutes(2), "app", "UPDATE", "public.person"));
        await File.AppendAllTextAsync(closed, CutAfterTheAuditPrefix(ServerLogFolder.AuditLine(Noon.AddMinutes(3), "app", "DELETE", "public.person")), TestContext.Current.CancellationToken);
        _ = folder.Write("postgresql-b.csv", Noon.AddMinutes(6), ServerLogFolder.AuditLine(Noon.AddMinutes(4), "app", "INSERT", "public.person"));

        var failure = await Assert.ThrowsAsync<InvalidDataException>(() => ReadingAsync(Noon, Noon.AddHours(1)));

        Assert.Equal("postgresql-a.csv", failure.Data[ServerAuditLog.FileKey]);
    }

    [Fact]
    public async Task ReadingACutFileWritesRenamesAndRemovesNothingInTheFolder()
    {
        var closed = folder.Write("postgresql-a.csv", Noon.AddMinutes(5), ServerLogFolder.AuditLine(Noon, "app", "DELETE", "public.person"));
        await File.AppendAllTextAsync(closed, CutAfterTheAuditPrefix(ServerLogFolder.AuditLine(Noon.AddMinutes(1), "app", "INSERT", "public.person")), TestContext.Current.CancellationToken);
        _ = folder.Write("postgresql-b.csv", Noon.AddMinutes(6), ServerLogFolder.AuditLine(Noon.AddMinutes(2), "app", "UPDATE", "public.person"));
        var before = await SnapshotAsync();

        _ = await ReadingAsync(Noon, Noon.AddHours(1));

        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task ErrorNamesTheFileItFailedOnAndNothingOfItsLines()
    {
        var line = ServerLogFolder.AuditLine(Noon, "app", "INSERT", "public.person", "zqx-text").Replace(" UTC,", " -03,", StringComparison.Ordinal);
        _ = folder.Write("postgresql-a.csv", Noon, line);

        var failure = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(Noon, Noon.AddHours(1)));

        Assert.Equal("postgresql-a.csv", failure.Data[ServerAuditLog.FileKey]);
    }

    public void Dispose() => folder.Dispose();

    /// <summary>The line as far as the audit prefix and no further, as a file the server's fall left it: no audit parts and no line break.</summary>
    private static string CutAfterTheAuditPrefix(string whole) =>
        whole[..(whole.IndexOf("AUDIT: SESSION,1,1", StringComparison.Ordinal) + "AUDIT: SESSION,1,1".Length)];

    /// <summary>Every file of the folder with what a write, a rename or a removal would change: the name, the length, the moment of the last write and the content.</summary>
    private async Task<List<(string Name, long Length, DateTime Written, string Content)>> SnapshotAsync()
    {
        var files = new List<(string Name, long Length, DateTime Written, string Content)>();
        foreach (var file in new DirectoryInfo(folder.Path).EnumerateFiles().OrderBy(file => file.Name, StringComparer.Ordinal))
        {
            files.Add((file.Name, file.Length, file.LastWriteTimeUtc, await File.ReadAllTextAsync(file.FullName, TestContext.Current.CancellationToken)));
        }

        return files;
    }

    private async Task<IReadOnlyList<ServerAuditEntry>> ReadAsync(DateTimeOffset from, DateTimeOffset to) => (await ReadingAsync(from, to)).Entries;

    private Task<ServerAuditReading> ReadingAsync(DateTimeOffset from, DateTimeOffset to) =>
        new ServerAuditLog(folder.Path).ReadAsync(from, to, TestContext.Current.CancellationToken);
}
