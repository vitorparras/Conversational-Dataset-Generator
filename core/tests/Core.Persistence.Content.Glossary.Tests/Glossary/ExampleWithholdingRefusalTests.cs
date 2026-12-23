using Core.Persistence.Content.Glossary;
using Core.Persistence.Custody;
using Core.Persistence.Tests.Content;
using Core.Persistence.Tests.Fixtures;
using Core.Persistence.Tests.Reversal;
using Npgsql;

namespace Core.Persistence.Tests.Glossary;

/// <summary>What the withholding answers when it cannot be done: the texts missing by name, the refusal of the chain as the chain's, the conflict that does not pass as nothing withheld, and any other as it came.</summary>
[Trait("Category", "Database")]
public sealed class ExampleWithholdingRefusalTests
{
    private const long Curator = 3;
    private const string Example = "exemplo zqx um";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [DatabaseFact]
    public async Task TextsMissingAreRefusedByName()
    {
        await using var world = await ContentWorld.CreateAsync();

        var refused = await Assert.ThrowsAsync<ArgumentNullException>(() => new ExampleWithholding(world.DataSource, world.Content).WithholdAsync(1, null, null!, Token));

        Assert.Equal("texts", refused.ParamName);
    }

    [DatabaseFact]
    public async Task ChainThatIsBrokenIsToldAsTheChainBroken()
    {
        await using var world = await RefusedWithAsync("CE002");

        _ = await Assert.ThrowsAsync<CustodyChainBrokenException>(() => WithholdAsync(world));
    }

    [DatabaseFact]
    public async Task ConflictThatDoesNotPassSaysNothingWasWithheld()
    {
        await using var world = await RefusedWithAsync("40001");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => WithholdAsync(world));

        Assert.Equal("The examples that occur in the material could not be withheld.", refused.Message);
        Assert.Equal("40001", Assert.IsType<PostgresException>(refused.InnerException).SqlState);
    }

    [DatabaseFact]
    public async Task RefusalWithNoMeaningOfItsOwnIsToldAsTheDatabaseToldIt()
    {
        await using var world = await RefusedWithAsync("22000");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => WithholdAsync(world));

        Assert.Equal("22000", refused.SqlState);
    }

    private static async Task<ContentWorld> RefusedWithAsync(string sqlState)
    {
        var world = await ContentWorld.CreateAsync();
        Assert.Equal(GlossaryOutcome.Recorded, (await world.Glossary.RecordAsync(1, Curator, new GlossaryDraft("termo", "sentido", "contexto", Example), Token)).Outcome);
        await ReversalReveals.RefuseTheFirstInTheChainAsync(world, "example_withheld", 99, sqlState);
        return world;
    }

    private static Task WithholdAsync(ContentWorld world) => new ExampleWithholding(world.DataSource, world.Content).WithholdAsync(1, null, [Example], Token);
}
