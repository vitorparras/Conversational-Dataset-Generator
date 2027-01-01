using System.Globalization;
using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The readings of the pseudonymized text of an item, or of the items of a material together, are counted in the chain, by the item and by the person who read it, and nothing is
/// counted for anyone else.
/// </summary>
public sealed class ItemReadingsTests
{
    // Port 1 refuses at once: a check that let a refused call through would fail on the connection, not on the argument.
    private const string Unreachable = "Host=127.0.0.1;Port=1;Username=u;Database=d;Timeout=2;Pooling=false";

    [DatabaseFact]
    [Trait("Category", "Database")]
    public async Task EachReadingOfThePersonIsCountedAndNoneOfAnotherItemOrPerson()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var curator = await world.PersonAsync("zqx-curator");
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), TestContext.Current.CancellationToken);
        var other = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqy", "sanitizado zqy", "pseudonimizado zqy"), TestContext.Current.CancellationToken);
        for (var reading = 0; reading < 2; reading++)
        {
            var result = await world.Reader.ReadAsync(new ContentRead(ContentActor.Person(reader), ContentColumns.PseudonymizedText, 1, item), TestContext.Current.CancellationToken);
            Assert.Equal(ContentReadOutcome.Read, result.Outcome);
        }

        var readings = new ItemReadings(world.DataSource);

        Assert.Equal(
            (2L, 0L, 0L),
            (await readings.CountAsync(ContentActor.Person(reader), 1, item, TestContext.Current.CancellationToken),
             await readings.CountAsync(ContentActor.Person(reader), 1, other, TestContext.Current.CancellationToken),
             await readings.CountAsync(ContentActor.Person(curator), 1, item, TestContext.Current.CancellationToken)));
        Assert.Equal(
            (2L, 0L, 0L),
            (await readings.CountAsync(ContentActor.Person(reader), 1, [item, other], item, TestContext.Current.CancellationToken),
             await readings.CountAsync(ContentActor.Person(reader), 1, [other], other, TestContext.Current.CancellationToken),
             await readings.CountAsync(ContentActor.Person(curator), 1, [item, other], item, TestContext.Current.CancellationToken)));
    }

    [DatabaseTheory]
    [InlineData("UPDATE public.domain_grant SET revoked_at = now() WHERE domain_id = 1 AND person_id = ")]
    [InlineData("UPDATE public.person SET active = false WHERE id = ")]
    [Trait("Category", "Database")]
    public async Task WhoLostTheDomainHasNoCountAndNotACountOfZero(string losing)
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), TestContext.Current.CancellationToken);
        var readings = new ItemReadings(world.DataSource);
        var before = await readings.CountAsync(ContentActor.Person(reader), 1, item, TestContext.Current.CancellationToken);
        await world.Database.RunAsOwnerAsync(string.Create(CultureInfo.InvariantCulture, $"{losing}{reader}"));

        var ofTheItem = await readings.CountAsync(ContentActor.Person(reader), 1, item, TestContext.Current.CancellationToken);
        var ofTheMaterial = await readings.CountAsync(ContentActor.Person(reader), 1, [item], item, TestContext.Current.CancellationToken);

        Assert.Equal((0L, null, null), (before, ofTheItem, ofTheMaterial));
    }

    [DatabaseFact]
    [Trait("Category", "Database")]
    public async Task TwoPeopleReadingTheSameMaterialAreCountedEachTheirOwn()
    {
        await using var world = await ContentWorld.CreateAsync();
        var reader = await world.PersonAsync("zqx-active");
        var curator = await world.PersonAsync("zqx-curator");
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), TestContext.Current.CancellationToken);
        var other = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqy", "sanitizado zqy", "pseudonimizado zqy"), TestContext.Current.CancellationToken);
        foreach (var (person, read) in new[] { (reader, item), (reader, other), (reader, other), (curator, other) })
        {
            var result = await world.Reader.ReadAsync(new ContentRead(ContentActor.Person(person), ContentColumns.PseudonymizedText, 1, read), TestContext.Current.CancellationToken);
            Assert.Equal(ContentReadOutcome.Read, result.Outcome);
        }

        var readings = new ItemReadings(world.DataSource);

        Assert.Equal(
            (3L, 1L),
            (await readings.CountAsync(ContentActor.Person(reader), 1, [item, other], item, TestContext.Current.CancellationToken),
             await readings.CountAsync(ContentActor.Person(curator), 1, [item, other], item, TestContext.Current.CancellationToken)));
    }

    [DatabaseFact]
    [Trait("Category", "Database")]
    public async Task ReadingsBeforeThePersonRecordedTheTargetAreNotCounted()
    {
        await using var world = await ContentWorld.CreateAsync();
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var (reader, curator) = (await world.PersonAsync("zqx-active"), await world.PersonAsync("zqx-curator"));
        var item = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqx", "sanitizado zqx", "pseudonimizado zqx"), TestContext.Current.CancellationToken);
        var other = await world.Writer.AddPseudonymizedItemAsync(1, ItemTexts.PseudonymizedItem("bruto zqy", "sanitizado zqy", "pseudonimizado zqy"), TestContext.Current.CancellationToken);
        foreach (var (person, read) in new[] { (reader, item), (reader, other), (curator, item) })
        {
            await ReadAsync(world, person, read);
        }

        _ = await SeededAnnotations.RecordAsync(world.DataSource, 1, reader, item);
        await ReadAsync(world, reader, other);
        var readings = new ItemReadings(world.DataSource);

        Assert.Equal(
            (1L, 2L, 1L),
            (await readings.CountAsync(ContentActor.Person(reader), 1, [item, other], item, TestContext.Current.CancellationToken),
             await readings.CountAsync(ContentActor.Person(reader), 1, [other], other, TestContext.Current.CancellationToken),
             await readings.CountAsync(ContentActor.Person(curator), 1, [item, other], item, TestContext.Current.CancellationToken)));
    }

    // Each refusal is checked with arguments that would pass the checks after it, so that the one named is the one that refuses.
    [Fact]
    public async Task ActorMissingIsRefused()
    {
        await using var source = NpgsqlDataSource.Create(Unreachable);

        var refusal = await Assert.ThrowsAsync<ArgumentNullException>(() => new ItemReadings(source).CountAsync(null!, 1, 1, TestContext.Current.CancellationToken));

        Assert.Equal("actor", refusal.ParamName);
    }

    [Theory]
    [InlineData(0, 1, "domainId")]
    [InlineData(1, 0, "itemId")]
    public async Task IdentifierThatIsNotPositiveIsRefusedBeforeTheActor(int domainId, long itemId, string named)
    {
        await using var source = NpgsqlDataSource.Create(Unreachable);

        var refusal = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => new ItemReadings(source).CountAsync(ContentActor.Of(SystemWork.GuaranteeCheck), domainId, itemId, TestContext.Current.CancellationToken));

        Assert.Equal(named, refusal.ParamName);
    }

    [Fact]
    public async Task WorkOfTheSystemIsRefusedForItReadsNoText()
    {
        await using var source = NpgsqlDataSource.Create(Unreachable);

        var refusal = await Assert.ThrowsAsync<ArgumentException>(
            () => new ItemReadings(source).CountAsync(ContentActor.Of(SystemWork.GuaranteeCheck), 1, 1, TestContext.Current.CancellationToken));

        Assert.Equal("actor", refusal.ParamName);
        Assert.StartsWith("Only a person reads the text of an item.", refusal.Message, StringComparison.Ordinal);
    }

    private static async Task ReadAsync(ContentWorld world, long person, long item)
    {
        var read = new ContentRead(ContentActor.Person(person), ContentColumns.PseudonymizedText, 1, item);
        Assert.Equal(ContentReadOutcome.Read, (await world.Reader.ReadAsync(read, TestContext.Current.CancellationToken)).Outcome);
    }
}
