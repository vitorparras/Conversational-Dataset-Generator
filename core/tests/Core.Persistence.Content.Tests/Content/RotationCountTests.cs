using Core.Persistence.Content.Rotation;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>The rotation and the rewrap say how many keys they wrapped again: one for each sealed row of the domain, whichever of the eight tables with a key holds it.</summary>
[Trait("Category", "Database")]
public sealed class RotationCountTests
{
    private const int OneOfEachTable = 8;
    private const string Register =
        "INSERT INTO public.derivation_label (label) VALUES ('texto-bruto/1/v1'), ('mapa-reversao/1/v1'), ('deslocamento-datas/1/v1'), "
        + "('texto-bruto/1/v2'), ('mapa-reversao/1/v2'), ('deslocamento-datas/1/v2')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RotationOfTheEpochCountsTheRowOfEachTable()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await OpaqueStorage.SeedAsync(world);
        using var epochs = SyntheticCustody.HoldingEpochs([1, 2], ContentWorld.Labels);

        Assert.Equal(OneOfEachTable, await new EpochRotation(world.DataSource, epochs.Keys).RotateAsync(Token));
    }

    [DatabaseFact]
    public async Task RewrapOfTheDomainAndItsStatusCountTheRowOfEachTable()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await OpaqueStorage.SeedAsync(world);
        _ = await world.ScalarAsync(Register);
        using var custody = SyntheticCustody.HoldingEpochs([1], [.. ContentWorld.Labels, "texto-bruto/1/v2", "mapa-reversao/1/v2", "deslocamento-datas/1/v2"]);
        var rewrap = new DomainRewrap(world.DataSource, 500);

        var before = await rewrap.StatusAsync(1, custody.Labels, Token);
        var rewrapped = await rewrap.RewrapAsync(1, custody.Keys, custody.Labels, Token);

        Assert.Equal(
            (new RewrapStatus(0, OneOfEachTable), OneOfEachTable, new RewrapStatus(OneOfEachTable, 0)),
            (before, rewrapped, await rewrap.StatusAsync(1, custody.Labels, Token)));
    }
}
