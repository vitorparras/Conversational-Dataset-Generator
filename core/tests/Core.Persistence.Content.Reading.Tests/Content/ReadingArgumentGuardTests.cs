using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Custody.Chain;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>What is missing, out of its bound or asked by whoever may not ask on the way into a reading is refused before any connection opens.</summary>
public sealed class ReadingArgumentGuardTests
{
    private static readonly ContentActor Reader = ContentActor.Person(1);
    private static readonly ContentActor TheSystem = ContentActor.Of(SystemWork.GuaranteeCheck);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ConstructorsRefuseWhatIsMissingByName()
    {
        using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var material = new MaterialReader(dataSource, custody.Content);

        Assert.Equal(
            ["dataSource", "material", "cut", "dataSource", "dataSource", "dataSource", "protectedContent"],
            [
                Assert.Throws<ArgumentNullException>(() => new AnnotatedSpanReader(null!, material, Cut)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new AnnotatedSpanReader(dataSource, null!, Cut)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new AnnotatedSpanReader(dataSource, material, null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new ItemReadings(null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new MaterialOutlineReader(null!)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new MaterialReader(null!, custody.Content)).ParamName,
                Assert.Throws<ArgumentNullException>(() => new MaterialReader(dataSource, null!)).ParamName,
            ]);
    }

    [Fact]
    public async Task CountOfAMaterialRefusesWhatItCannotCount()
    {
        using var dataSource = Unreachable();
        var readings = new ItemReadings(dataSource);

        // The domain is refused before the system is, so the two wrong at once show which guard spoke.
        Assert.Equal(
            ["actor", "itemIds", "domainId"],
            [
                (await Assert.ThrowsAsync<ArgumentNullException>(() => readings.CountAsync(null!, 1, [1L], 1, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => readings.CountAsync(Reader, 1, null!, 1, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => readings.CountAsync(TheSystem, 0, [1L], 1, Token))).ParamName,
            ]);
    }

    [Fact]
    public async Task OpeningOfABlockRefusesWhatItCannotOpen()
    {
        using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var material = new MaterialReader(dataSource, custody.Content);

        Assert.Equal(
            ["actor", "items", "actor", "item"],
            [
                (await Assert.ThrowsAsync<ArgumentNullException>(() => material.OpenAsync(null!, 1, [1L], Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => material.OpenAsync(Reader, 1, null!, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentNullException>(() => material.OpenOnceAsync(null!, 1, 1, 0, Token))).ParamName,
                (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => material.OpenOnceAsync(Reader, 1, 0, 0, Token))).ParamName,
            ]);
    }

    [Fact]
    public async Task ReadingThatOnlyAPersonMakesTellsTheSystemSo()
    {
        using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);

        var counted = await Assert.ThrowsAsync<ArgumentException>(() => new ItemReadings(dataSource).CountAsync(TheSystem, 1, [1L], 1, Token));
        var opened = await Assert.ThrowsAsync<ArgumentException>(() => new MaterialReader(dataSource, custody.Content).OpenAsync(TheSystem, 1, [1L], Token));

        Assert.StartsWith("Only a person reads the text of an item.", counted.Message, StringComparison.Ordinal);
        Assert.StartsWith("Only a person reads a block, under a grant.", opened.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ColumnThatIsNotProtectedIsRefusedWithTheReason()
    {
        using var dataSource = Unreachable();
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var reader = new ProtectedContentReader(dataSource, custody.Content, new CustodyChain(dataSource));
        var foreign = new ProtectedColumn("item_text", "recorded_at", ContentColumns.RawText.Purpose);

        var refused = await Assert.ThrowsAsync<ArgumentException>(() => reader.ReadAsync(new ContentRead(TheSystem, foreign, 1, 1), Token));

        Assert.StartsWith("The column is not a protected column of the content.", refused.Message, StringComparison.Ordinal);
    }

    private static string Cut(string text, int start, int end) => text[start..end];

    private static NpgsqlDataSource Unreachable() => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=u;Password=p;Database=d");
}
