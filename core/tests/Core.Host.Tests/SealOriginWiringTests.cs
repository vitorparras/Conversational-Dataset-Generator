using Core.Boundary.Http;
using Core.Host.Endpoints;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Verification;
using Core.Persistence.Tests.Fixtures;
using Core.Platform.Keys;
using Core.Tests.Support.Custody;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.Host.Tests;

/// <summary>The origin of the seal at the host (#558): the seal the host sends by itself carries the identifier, and a seal the chain was not compared with is not said to cover it.</summary>
public sealed class SealOriginWiringTests
{
    private static readonly Guid Installation = new("11111111-1111-4111-8111-111111111111");

    [DatabaseFact]
    [Trait("Category", "Database")]
    public async Task TheSealTheHostSendsByItselfCarriesTheIdentifierOfTheInstallation()
    {
        await using var database = await ScratchDatabase.MigratedAsync();
        await using var source = NpgsqlDataSource.Create(database.AppConnectionString);
        var keys = new FileMasterKeySource(CustodyFiles.Shared.KeyPath, CustodyFiles.Shared.LabelsPath, CustodyFiles.Shared.EpochsPath, AppContext.BaseDirectory);
        await using var startup = new ServiceCollection().AddSingleton(source).AddSingleton(new SealIdentity(Installation, keys, CompositionRoot.DerivationOf)).BuildServiceProvider();
        await using var host = new ServiceCollection().AddSingleton(startup).AddSingleton(TimeProvider.System).BuildServiceProvider();
        using var delivery = SealDelivery.To(new Uri("https://selo.example/envio"));

        var made = await SealSendingService.StepsOf(host, delivery)!.Make(TestContext.Current.CancellationToken);

        Assert.StartsWith($"CDG-SELO-2|{Installation}|", made.ToText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SealOutcome.OtherInstallation, false)]
    [InlineData(SealOutcome.NotAuthentic, false)]
    [InlineData(SealOutcome.Holds, true)]
    [InlineData(SealOutcome.DigestDiffers, true)]
    public void OnlyASealTheChainWasComparedWithIsSaidToCoverIt(SealOutcome outcome, bool covers)
    {
        var seal = new SealComparison { Sealed = ChainSeal.Of(DateTimeOffset.UnixEpoch, 3, new byte[32]), Outcome = outcome };
        var verification = new ChainVerification
        {
            Scope = VerificationScope.Installation,
            EventsRead = 3,
            VerifiedAt = DateTimeOffset.UnixEpoch,
            Recorded = new CustodyResult { Outcome = CustodyOutcome.Appended, Sequence = 4 },
            Seal = seal,
        };

        var protections = Enum.GetValues<SealSituation>().Select(situation => SealVerificationShown.Of(verification, seal, situation, null).Protection);

        Assert.All(protections, words => Assert.Equal(covers, !words.Contains("não foi comparada com o selo", StringComparison.Ordinal)));
    }
}
