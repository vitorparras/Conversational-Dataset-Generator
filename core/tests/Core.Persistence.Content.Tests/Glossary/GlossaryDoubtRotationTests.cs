using Core.Persistence.Content;
using Core.Persistence.Content.Emptying;
using Core.Persistence.Content.Rotation;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;

namespace Core.Persistence.Tests.Glossary;

/// <summary>The key of a doubt goes where the keys of the other sealed rows go, and a doubt whose key went with the text is passed over.</summary>
[Trait("Category", "Database")]
public sealed class GlossaryDoubtRotationTests
{
    private const long Curator = 3;
    private const string Term = "zqx-termo";
    private const string Epochs = "SELECT pg_catalog.string_agg(coalesce(dek_epoch::text, '-'), ',' ORDER BY id) FROM content.glossary_doubt";
    private const string Used = "SELECT pg_catalog.string_agg(u.dek_epoch::text, ',' ORDER BY u.dek_epoch) FROM (" + ContentQueries.ReadEpochsInUse + ") u";
    private const string Register = "INSERT INTO public.derivation_label (label) VALUES ('texto-bruto/1/v1'), ('mapa-reversao/1/v1'), ('texto-bruto/2/v1'), ('mapa-reversao/2/v1'), "
        + "('texto-bruto/1/v2')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RotationOfTheEpochCarriesTheDoubtToTheNewestEpoch()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RaisedAndEmptiedAsync(world);
        using var epochs = SyntheticCustody.HoldingEpochs([1, 2], ContentWorld.Labels);
        using var onlyTheNewest = SyntheticCustody.Holding(2, ContentWorld.Labels);

        _ = await new EpochRotation(world.DataSource, epochs.Keys).RotateAsync(Token);

        Assert.Equal("-,2", await world.AsSuperuserInDomainAsync(1, Epochs));
        await AssertReadsAsync(world, onlyTheNewest);
    }

    [DatabaseFact]
    public async Task RewrapOfTheDomainCarriesTheDoubtToTheNewestLabelAndItsStatusCountsIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.ScalarAsync(Register);
        using var custody = SyntheticCustody.HoldingEpochs([1], [.. ContentWorld.Labels, "texto-bruto/1/v2"]);
        var rewrap = new DomainRewrap(world.DataSource, 500);
        var item = await world.AssignedItemAsync();
        var without = await rewrap.StatusAsync(1, custody.Labels, Token);
        _ = await world.RaiseDoubtAsync(Term, item);

        var behind = await rewrap.StatusAsync(1, custody.Labels, Token);
        var rewrapped = await rewrap.RewrapAsync(1, custody.Keys, custody.Labels, Token);

        var key = (byte[])(await world.AsSuperuserInDomainAsync(1, "SELECT dek_wrapped FROM content.glossary_doubt"))!;
        Assert.Equal((without with { Behind = without.Behind + 1 }, behind.Behind, "texto-bruto/1/v2"), (behind, rewrapped, EnvelopeCipher.LabelOf(key)));
        Assert.Equal(new RewrapStatus(behind.Current + behind.Behind, 0), await rewrap.StatusAsync(1, custody.Labels, Token));
        await AssertReadsAsync(world, custody);
    }

    [DatabaseFact]
    public async Task EpochOfADoubtIsReadAmongTheOnesInUse()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RaisedAndEmptiedAsync(world);
        _ = await world.AsSuperuserAsync(
            "ALTER TABLE content.glossary_doubt DISABLE TRIGGER glossary_doubt_change_is_bounded; UPDATE content.glossary_doubt SET dek_epoch = 7 WHERE dek_epoch IS NOT NULL; "
            + "ALTER TABLE content.glossary_doubt ENABLE ALWAYS TRIGGER glossary_doubt_change_is_bounded");

        Assert.Equal("1,7", await world.AsSuperuserInDomainAsync(1, Used));
    }

    /// <summary>Two doubts, the first without its term since the item was emptied.</summary>
    private static async Task RaisedAndEmptiedAsync(ContentWorld world)
    {
        var emptied = await world.AssignedItemAsync();
        _ = await world.RaiseDoubtAsync("zqx-apagado", emptied);
        _ = await world.RaiseDoubtAsync(Term);
        var outcome = await world.Emptier.EmptyAsync(
            new ItemEmptying(ContentActor.Person(Curator), 1, emptied, EmptyingMotive.ContractRequirement, "PROT-2026/0846"), Token);
        Assert.Equal(EmptyingOutcome.Emptied, outcome.Outcome);
    }

    private static async Task AssertReadsAsync(ContentWorld world, SyntheticCustody custody)
    {
        var open = await world.DoubtsWith(custody).ReadOpenAsync(ContentActor.Person(Curator), 1, Token);
        Assert.NotNull(open);
        Assert.Equal(Term, Assert.Single(open).Term);
    }
}
