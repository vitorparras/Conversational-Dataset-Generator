using Core.Host.Submissions;
using Core.Ingestion.Pseudonymizing;
using Core.Persistence.Content.Rerun;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// What the rerun of an item named by the conversation keeps of the analysis the names were grouped by: the versions of its model and of its contract, and everything else as the
/// rerun produced it; none when the maps named the names, with no analysis, and nothing when the rerun produced nothing.
/// </summary>
public sealed class RerunNamingTests
{
    private static readonly Resanitized Produced = new("ZQXMARCADOR fica longe", "v-zqx", "zqx@1", "trilha-zqx", [1], [0], Identical: false)
    {
        Pseudonymized = "ZQXPSEUDO fica longe",
        ModelVersion = "modelo-zqx-antigo",
        ContractVersion = "contrato-zqx-antigo",
    };

    [Fact]
    public void ProducedTakesTheVersionsOfTheAnalysisTheNamesWereGroupedBy()
    {
        var named = new NamingOutcome(ConversationNames.None, false) { ModelVersion = "modelo-zqx-1", ContractVersion = "contrato-zqx-2" };

        var recognized = RerunNaming.Recognized(Produced, named);

        Assert.Equal(Produced with { ModelVersion = "modelo-zqx-1", ContractVersion = "contrato-zqx-2" }, recognized);
    }

    [Fact]
    public void ProducedNamedByTheMapsWithNoAnalysisCarriesNoVersion()
    {
        var recognized = RerunNaming.Recognized(Produced, new NamingOutcome(ConversationNames.None, false));

        Assert.NotNull(recognized);
        Assert.Null(recognized.ModelVersion);
        Assert.Null(recognized.ContractVersion);
        Assert.Equal(Produced.Pseudonymized, recognized.Pseudonymized);
    }

    [Fact]
    public void NothingProducedStaysNothingWhateverTheAnalysis()
    {
        var named = new NamingOutcome(ConversationNames.None, false) { ModelVersion = "modelo-zqx-1", ContractVersion = "contrato-zqx-2" };

        Assert.Null(RerunNaming.Recognized(null, named));
    }
}
