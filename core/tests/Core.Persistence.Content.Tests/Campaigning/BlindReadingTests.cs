using Core.Persistence.Content;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Campaigning;

/// <summary>What who arbitrates sees of each reading: of who did not decide, the reason and no category; of who decided, the categories, the main one and whether it was derived.</summary>
[Trait("Category", "Database")]
public sealed class BlindReadingTests
{
    private const string Reason = "contexto-insuficiente";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task EachReadingShowsWhatItsAuthorDecidedOrWhyTheyDidNot()
    {
        await using var ready = await DivergenceCase.CreateAsync();
        await RecordAsync(ready, SeededAnnotations.Row(1, ready.World.First, ready.Item) with
        {
            Categories = null,
            Principal = null,
            PrincipalDerived = null,
            AxisValues = null,
            UndecidedReason = Reason,
        });
        await RecordAsync(ready, SeededAnnotations.Row(1, ready.World.Second, ready.Item) with { Categories = "zqx-cat-a\nzqx-cat-b", PrincipalDerived = true });
        var divergence = Assert.IsType<long>((await ready.StandingOfAsync(ready.Item)).DivergenceId);

        var read = await ready.Divergences.ReadAsync(1, divergence, ready.World.Arbiter, Token);

        Assert.NotNull(read);
        var undecided = Assert.Single(read.Readings, reading => reading.UndecidedReason is not null);
        var decided = Assert.Single(read.Readings, reading => reading.UndecidedReason is null);
        Assert.Equal((string.Empty, null, false, Reason), (string.Join(',', undecided.Categories), undecided.Principal, undecided.PrincipalDerived, undecided.UndecidedReason));
        Assert.Equal(("zqx-cat-a,zqx-cat-b", "zqx-cat-a", true), (string.Join(',', decided.Categories), decided.Principal, decided.PrincipalDerived));
    }

    private static async Task RecordAsync(DivergenceCase ready, AnnotationRow row) =>
        Assert.Equal(AnnotationOutcome.Recorded, (await CampaignCase.RecordAsync(ready.World, row)).Outcome);
}
