using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Content.Rotation;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;

namespace Core.Persistence.Tests.Glossary;

/// <summary>The key of an entry of the glossary goes where the keys of the other sealed rows go: the rotation of the epoch and the rewrap of the domain wrap it again, and the texts read as before.</summary>
[Trait("Category", "Database")]
public sealed class GlossaryRotationTests
{
    private const string Register = "INSERT INTO public.derivation_label (label) VALUES ('texto-bruto/1/v1'), ('mapa-reversao/1/v1'), ('texto-bruto/2/v1'), ('mapa-reversao/2/v1'), "
        + "('texto-bruto/1/v2')";

    private static readonly GlossaryDraft Draft = new("zqx-termo", "zqx-sentido", "zqx-contexto", "zqx-exemplo");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RotationOfTheEpochCarriesTheEntryToTheNewestEpoch()
    {
        await using var world = await ContentWorld.CreateAsync();
        await RecordedAsync(world);
        using var epochs = SyntheticCustody.HoldingEpochs([1, 2], ContentWorld.Labels);
        using var onlyTheNewest = SyntheticCustody.Holding(2, ContentWorld.Labels);

        _ = await new EpochRotation(world.DataSource, epochs.Keys).RotateAsync(Token);

        Assert.Equal(2, await world.InDomainAsync(1, "SELECT dek_epoch FROM content.glossary_entry"));
        await AssertReadsAsync(world, onlyTheNewest);
    }

    [DatabaseFact]
    public async Task RewrapOfTheDomainCarriesTheEntryToTheNewestLabelAndItsStatusCountsIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.ScalarAsync(Register);
        using var custody = SyntheticCustody.HoldingEpochs([1], [.. ContentWorld.Labels, "texto-bruto/1/v2"]);
        var rewrap = new DomainRewrap(world.DataSource, 500);
        var without = await rewrap.StatusAsync(1, custody.Labels, Token);
        await RecordedAsync(world);

        var behind = await rewrap.StatusAsync(1, custody.Labels, Token);
        var rewrapped = await rewrap.RewrapAsync(1, custody.Keys, custody.Labels, Token);

        var key = (byte[])(await world.InDomainAsync(1, "SELECT dek_wrapped FROM content.glossary_entry"))!;
        Assert.Equal((without with { Behind = without.Behind + 1 }, behind.Behind, "texto-bruto/1/v2"), (behind, rewrapped, EnvelopeCipher.LabelOf(key)));
        Assert.Equal(new RewrapStatus(behind.Current + behind.Behind, 0), await rewrap.StatusAsync(1, custody.Labels, Token));
        await AssertReadsAsync(world, custody);
    }

    [DatabaseFact]
    public async Task EpochOfAnEntryIsInUse()
    {
        await using var world = await ContentWorld.CreateAsync();
        var before = await world.InDomainAsync(1, ContentQueries.ReadEpochsInUse);

        await RecordedAsync(world);

        Assert.Null(before);
        Assert.Equal(1, await world.InDomainAsync(1, ContentQueries.ReadEpochsInUse));
    }

    private static async Task RecordedAsync(ContentWorld world)
    {
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, 3, Draft, Token)).Outcome);
        await world.CheckGlossaryAsync();
    }

    private static async Task AssertReadsAsync(ContentWorld world, SyntheticCustody custody)
    {
        var all = await world.GlossaryWith(custody).ReadAsync(world.Actor, 1, Token);
        Assert.NotNull(all);
        var read = Assert.Single(all);
        Assert.Equal((Draft.Term, Draft.Meaning, Draft.Context, Draft.Example), (read.Term, read.Meaning, read.Context, read.Example));
    }
}
