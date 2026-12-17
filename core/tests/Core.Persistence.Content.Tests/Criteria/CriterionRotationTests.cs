using Core.Persistence.Content;
using Core.Persistence.Content.Criteria;
using Core.Persistence.Content.Rotation;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;

namespace Core.Persistence.Tests.Criteria;

/// <summary>The key of a decision of criterion goes where the keys of the other sealed rows go: the rotation of the epoch and the rewrap of the domain wrap it again, and the texts read as before.</summary>
[Trait("Category", "Database")]
public sealed class CriterionRotationTests
{
    private const string Register = "INSERT INTO public.derivation_label (label) VALUES ('texto-bruto/1/v1'), ('mapa-reversao/1/v1'), ('texto-bruto/2/v1'), ('mapa-reversao/2/v1'), "
        + "('texto-bruto/1/v2')";

    private static readonly CriterionDraft Draft = new("zqx-pergunta", "zqx-decisao", "zqx-razao");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task RotationOfTheEpochCarriesTheDecisionToTheNewestEpoch()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.Criteria.RecordAsync(1, 3, Draft, Token);
        using var epochs = SyntheticCustody.HoldingEpochs([1, 2], ContentWorld.Labels);
        using var onlyTheNewest = SyntheticCustody.Holding(2, ContentWorld.Labels);

        _ = await new EpochRotation(world.DataSource, epochs.Keys).RotateAsync(Token);

        Assert.Equal(2, await world.InDomainAsync(1, "SELECT dek_epoch FROM content.criterion_decision"));
        await AssertReadsAsync(world, onlyTheNewest);
    }

    [DatabaseFact]
    public async Task RewrapOfTheDomainCarriesTheDecisionToTheNewestLabelAndItsStatusCountsIt()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.ScalarAsync(Register);
        using var custody = SyntheticCustody.HoldingEpochs([1], [.. ContentWorld.Labels, "texto-bruto/1/v2"]);
        var rewrap = new DomainRewrap(world.DataSource, 500);
        var without = await rewrap.StatusAsync(1, custody.Labels, Token);
        _ = await world.Criteria.RecordAsync(1, 3, Draft, Token);

        var behind = await rewrap.StatusAsync(1, custody.Labels, Token);
        var rewrapped = await rewrap.RewrapAsync(1, custody.Keys, custody.Labels, Token);

        var key = (byte[])(await world.InDomainAsync(1, "SELECT dek_wrapped FROM content.criterion_decision"))!;
        Assert.Equal((without with { Behind = without.Behind + 1 }, behind.Behind, "texto-bruto/1/v2"), (behind, rewrapped, EnvelopeCipher.LabelOf(key)));
        Assert.Equal(new RewrapStatus(behind.Current + behind.Behind, 0), await rewrap.StatusAsync(1, custody.Labels, Token));
        await AssertReadsAsync(world, custody);
    }

    [DatabaseFact]
    public async Task EpochOfADecisionIsInUse()
    {
        await using var world = await ContentWorld.CreateAsync();
        var before = await world.InDomainAsync(1, ContentQueries.ReadEpochsInUse);

        _ = await world.Criteria.RecordAsync(1, 3, Draft, Token);

        Assert.Null(before);
        Assert.Equal(1, await world.InDomainAsync(1, ContentQueries.ReadEpochsInUse));
    }

    [DatabaseFact]
    public async Task DecisionWhoseKeyWasDeclaredLostClosesTheReading()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.Criteria.RecordAsync(1, 3, Draft, Token);
        Assert.True(KeyLossScope.TryRead("texto-bruto/1/v1", out var scope));

        var declared = await new CustodyChain(world.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token);

        Assert.Equal(CustodyOutcome.Appended, declared.Outcome);
        Assert.Null(await world.Criteria.ReadAsync(world.Actor, 1, at: null, Token));
    }

    private static async Task AssertReadsAsync(ContentWorld world, SyntheticCustody custody)
    {
        var all = await new CriterionDecisions(world.DataSource, custody.Content).ReadAsync(world.Actor, 1, at: null, Token);
        Assert.NotNull(all);
        var read = Assert.Single(all);
        Assert.Equal((Draft.Question, Draft.Decision, Draft.Reason), (read.Question, read.Decision, read.Reason));
    }
}
