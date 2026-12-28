using Core.Persistence.Content;
using Core.Persistence.Content.Campaigning;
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

    private const string FlipTheLastKey =
        "ALTER TABLE content.export_request DISABLE TRIGGER export_request_change_is_bounded; "
        + "UPDATE content.export_request SET dek_wrapped = set_byte(dek_wrapped, length(dek_wrapped) - 1, get_byte(dek_wrapped, length(dek_wrapped) - 1) # 1) "
        + "WHERE id = (SELECT max(id) FROM content.export_request); "
        + "ALTER TABLE content.export_request ENABLE ALWAYS TRIGGER export_request_change_is_bounded";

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
    public async Task RotationThatMeetsARequestWhoseKeyDoesNotOpenChangesNoKeyAndRunsWholeOnceItOpens()
    {
        const string Epochs = "SELECT string_agg(dek_epoch::text, ',' ORDER BY id) FROM content.export_request";
        await using var world = await ContentWorld.CreateAsync();
        var (first, last) = await AskTwiceAsync(world);
        using var epochs = SyntheticCustody.HoldingEpochs([1, 2], ContentWorld.Labels);
        using var onlyTheNewest = SyntheticCustody.Holding(2, ContentWorld.Labels);
        var rotation = new EpochRotation(world.DataSource, epochs.Keys);
        _ = await world.AsSuperuserAsync(FlipTheLastKey);

        _ = await Assert.ThrowsAsync<EnvelopeRefusedException>(() => rotation.RotateAsync(Token));

        var stopped = (await world.AsSuperuserInDomainAsync(1, Epochs), await world.ScalarAsync("SELECT count(*) FROM public.custody_event WHERE step = 'epoch_rotated'"));
        _ = await world.AsSuperuserAsync(FlipTheLastKey);
        _ = await rotation.RotateAsync(Token);
        Assert.Equal(("1,1", 0L), stopped);
        Assert.Equal("2,2", await world.AsSuperuserInDomainAsync(1, Epochs));
        Assert.Equal(Recipient, await OpenAsync(world, onlyTheNewest.Content, ContentColumns.ExportRecipient, first));
        Assert.Equal(Recipient, await OpenAsync(world, onlyTheNewest.Content, ContentColumns.ExportRecipient, last));
    }

    [DatabaseFact]
    public async Task RewrapThatMeetsARequestWhoseKeyDoesNotOpenKeepsTheBatchesCommittedAndTheNextOneGoesOnFromThere()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.ScalarAsync(Register);
        using var custody = SyntheticCustody.HoldingEpochs([1], [.. ContentWorld.Labels, "texto-bruto/1/v2"]);
        var rewrap = new DomainRewrap(world.DataSource, 1);
        var (first, last) = await AskTwiceAsync(world);
        _ = await world.AsSuperuserAsync(FlipTheLastKey);

        _ = await Assert.ThrowsAsync<EnvelopeRefusedException>(() => rewrap.RewrapAsync(1, custody.Keys, custody.Labels, Token));

        var stopped = (await LabelAsync(world, first), await LabelAsync(world, last));
        _ = await world.AsSuperuserAsync(FlipTheLastKey);
        var rewrapped = await rewrap.RewrapAsync(1, custody.Keys, custody.Labels, Token);
        Assert.Equal(("texto-bruto/1/v2", "texto-bruto/1/v1"), stopped);
        Assert.Equal((1, "texto-bruto/1/v2"), (rewrapped, await LabelAsync(world, last)));
        Assert.Equal(Recipient, await OpenAsync(world, custody.Content, ContentColumns.ExportRecipient, first));
        Assert.Equal(Recipient, await OpenAsync(world, custody.Content, ContentColumns.ExportRecipient, last));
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

    private static async Task<(long First, long Last)> AskTwiceAsync(ContentWorld world)
    {
        var first = await AskAsync(world, Recipient);
        var campaign = (long)(await world.AsSuperuserInDomainAsync(1, "SELECT campaign_id FROM content.export_request WHERE id = @id", ("id", first)))!;
        var again = await world.ExportRequests.AskAsync(new CampaignAct(1, Curator), Draft(campaign, Recipient), Token);
        Assert.Equal(CampaignOutcome.Done, again.Outcome);
        return (first, (long)(await world.AsSuperuserInDomainAsync(1, "SELECT max(id) FROM content.export_request"))!);
    }

    private static async Task<string> LabelAsync(ContentWorld world, long request) =>
        EnvelopeCipher.LabelOf((byte[])(await world.AsSuperuserInDomainAsync(1, "SELECT dek_wrapped FROM content.export_request WHERE id = @id", ("id", request)))!);
}
