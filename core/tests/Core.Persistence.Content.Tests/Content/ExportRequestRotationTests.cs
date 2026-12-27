using Core.Persistence.Content;
using Core.Persistence.Content.Rotation;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using static Core.Persistence.Tests.Content.SeededExportRequests;

namespace Core.Persistence.Tests.Content;

/// <summary>The key of a request to export goes where the keys of the other sealed rows go, and who receives it still opens after.</summary>
[Trait("Category", "Database")]
public sealed class ExportRequestRotationTests
{
    private const string Recipient = "zqx-quem-recebe";
    private const string Used = "SELECT pg_catalog.string_agg(u.dek_epoch::text, ',' ORDER BY u.dek_epoch) FROM (" + ContentQueries.ReadEpochsInUse + ") u";
    private const string Register = "INSERT INTO public.derivation_label (label) VALUES ('texto-bruto/1/v1'), ('mapa-reversao/1/v1'), ('texto-bruto/2/v1'), ('mapa-reversao/2/v1'), "
        + "('texto-bruto/1/v2')";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task KeyRotationReachesTheRecipient()
    {
        await using var world = await ContentWorld.CreateAsync();
        var request = await AskAsync(world, Recipient);
        using var epochs = SyntheticCustody.HoldingEpochs([1, 2], ContentWorld.Labels);
        using var onlyTheNewest = SyntheticCustody.Holding(2, ContentWorld.Labels);

        _ = await new EpochRotation(world.DataSource, epochs.Keys).RotateAsync(Token);

        Assert.Equal(2, await world.AsSuperuserInDomainAsync(1, "SELECT dek_epoch FROM content.export_request"));
        Assert.Equal(Recipient, await OpenAsync(world, onlyTheNewest.Content, ContentColumns.ExportRecipient, request));
    }

    [DatabaseFact]
    public async Task RewrapOfTheDomainCarriesTheRequestToTheNewestLabelAndItsStatusCountsIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.ScalarAsync(Register);
        using var custody = SyntheticCustody.HoldingEpochs([1], [.. ContentWorld.Labels, "texto-bruto/1/v2"]);
        var rewrap = new DomainRewrap(world.DataSource, 500);
        var without = await rewrap.StatusAsync(1, custody.Labels, Token);
        var request = await AskAsync(world, Recipient);

        var behind = await rewrap.StatusAsync(1, custody.Labels, Token);
        var rewrapped = await rewrap.RewrapAsync(1, custody.Keys, custody.Labels, Token);

        var key = (byte[])(await world.AsSuperuserInDomainAsync(1, "SELECT dek_wrapped FROM content.export_request"))!;
        Assert.Equal((without with { Behind = without.Behind + 1 }, behind.Behind, "texto-bruto/1/v2"), (behind, rewrapped, EnvelopeCipher.LabelOf(key)));
        Assert.Equal(new RewrapStatus(behind.Current + behind.Behind, 0), await rewrap.StatusAsync(1, custody.Labels, Token));
        Assert.Equal(Recipient, await OpenAsync(world, custody.Content, ContentColumns.ExportRecipient, request));
    }

    [DatabaseFact]
    public async Task EpochOfARequestIsReadAmongTheOnesInUse()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await AskAsync(world);
        _ = await world.AsSuperuserAsync(
            "ALTER TABLE content.export_request DISABLE TRIGGER export_request_change_is_bounded; UPDATE content.export_request SET dek_epoch = 7; "
            + "ALTER TABLE content.export_request ENABLE ALWAYS TRIGGER export_request_change_is_bounded");

        Assert.Equal("7", await world.AsSuperuserInDomainAsync(1, Used));
    }
}
