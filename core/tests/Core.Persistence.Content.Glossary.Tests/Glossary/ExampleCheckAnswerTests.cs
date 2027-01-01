using Core.Persistence.Content;
using Core.Persistence.Content.Glossary;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Glossary;

/// <summary>What the check of the examples answers of a text nobody opens again, and of a version by its name, in use or not.</summary>
[Trait("Category", "Database")]
public sealed class ExampleCheckAnswerTests
{
    private const string Newer = "ensaio-2";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TextUnderAKeyDeclaredLostIsCountedAsNotOpenedForTheExampleOfAnEntry()
    {
        await using var world = await ContentWorld.CreateAsync();
        _ = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx"), Token);
        Assert.True(KeyLossScope.TryRead("texto-bruto/1/v1", out var scope));
        Assert.Equal(CustodyOutcome.Appended, (await new CustodyChain(world.DataSource).AppendAsync(CustodyEvent.KeyLossDeclared(scope!, KeyLossAttempts.SafekeepingCopy), Token)).Outcome);

        var after = await new ExampleCheck(world.DataSource, world.Reader).LookOnAsync(1, "exemplo zqx ausente", new(0, 0, 0, 0), Token);

        Assert.Equal((false, true, 1, 1, 1), (after.Found, after.IsWhole, after.Checked, after.Total, after.Unopened));
    }

    [DatabaseFact]
    public async Task OnlyAVersionThatIsNoLongerTheOneInUseComesBack()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(1, ItemTexts.Of("texto bruto sintetico zqx"), Token);
        await SeededAnnotations.VersionAsync(world.DataSource, 1);
        var row = new TaxonomyVersionRow(
            1, "zqx-dominio-1", Newer, new string('b', 64), "zqx-cat-a\nzqx-cat-b", "zqx-eixo/baixo\nzqx-eixo/alto", "contexto-insuficiente\nfora-da-taxonomia");
        Assert.Null(await new TaxonomyVersions(world.DataSource).RecordAsync([row], Token));

        var back = await ExampleCheck.BackInUseAsync(world.DataSource, 1, SeededAnnotations.Version, Token);

        Assert.Equal((item, true), (back?.LastItem, back?.MaterialCameIn));
        Assert.Null(await ExampleCheck.BackInUseAsync(world.DataSource, 1, Newer, Token));
        Assert.Null(await ExampleCheck.BackInUseAsync(world.DataSource, 1, "zqx-nunca-gravada", Token));
    }

    [DatabaseFact]
    public async Task VersionThatComesBackIsRecordedOnceWithTheLastItemLookedIn()
    {
        await using var world = await ContentWorld.CreateAsync();

        var isRecorded = await ExampleCheck.RecordBackInUseAsync(world.DataSource, 1, new VersionBackInUse(7, 12, true), Token);

        Assert.True(isRecorded);
        Assert.Equal("versao/7/item/12", await world.ScalarAsync("SELECT string_agg(reference, ',') FROM public.custody_event WHERE step = 'taxonomy_examples_checked'"));
    }
}
