using Core.Boundary.Contracts;
using Core.Host.Submissions;
using Core.Host.Tests.Analysis;
using Core.Persistence.Tests.Fixtures;

namespace Core.Host.Tests.Submissions;

/// <summary>
/// The versions of the model and of the contract of the recognizer kept with each item a submission stores (issue 1117, decision 0015): the model the answer of its analysis gave and the
/// contract it was asked under, and no model when the answer gave none.
/// </summary>
[Trait("Category", "Database")]
public sealed class SubmissionRecognizerVersionsTests
{
    private const string Versions = "SELECT coalesce(model_version, '-') || '|' || coalesce(contract_version, '-') FROM content.item_text ORDER BY id";

    [DatabaseFact]
    public async Task EachItemKeepsTheModelThatAnsweredItsAnalysisAndTheContractItWasAskedUnder()
    {
        await using var world = await SubmissionWorld.CreateAsync();

        var kept = await world.SubmitAsync(SubmissionWorld.Request());

        Assert.Equal((SubmissionState.Accepted, $"zqx-model-0027|{ContractVersion.Current}"), (kept.State, (await world.StoredAsync(Versions)).Distinct().Single()));
    }

    [DatabaseFact]
    public async Task AnswerThatGivesNoModelLeavesTheItemWithNoneAndTheContractItWasAskedUnder()
    {
        var silent = new AnsweringRecognizer(RecognitionOutcome.Analyzed(new AnalysisResponse([], ModelVersion: null)));
        await using var world = await SubmissionWorld.CreateAsync(recognizer: silent);

        var kept = await world.SubmitAsync(SubmissionWorld.Request());

        Assert.Equal((SubmissionState.Accepted, $"-|{ContractVersion.Current}"), (kept.State, (await world.StoredAsync(Versions)).Distinct().Single()));
    }
}
