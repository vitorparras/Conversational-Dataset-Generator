using Core.Boundary.Contracts;
using Core.Ingestion.Deciding;

namespace Core.Ingestion.Tests.Deciding;

/// <summary>
/// The item decided carries the version of the model that answered its analysis and of the contract it was asked under (issue 1117, decision 0015): the model as the answer gave it,
/// none when the answer gave none, one that is not a name, an at sign and a version, or one longer than the item keeps, and never one the answer did not give.
/// </summary>
public sealed class DecidedRecognizerVersionsTests
{
    private const string LongerThanKept =
        "zqx@123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx0123456789zqx012345678";

    private static Material Conversation => Found.Accepted(MaterialForm.Conversation, Units.Message("ZQXA oi", "ZQXUM", 1), Units.Message("viu ZQXA", "ZQXDOIS", 2));

    [Fact]
    public void ItemAnalysedWholeKeepsTheModelOfItsAnswerAndTheContractItWasAskedUnder()
    {
        var decided = DecidedMaterial.Decide(Conversation, Answered("zqx-model@7")).Decided!;

        Assert.Equal(("zqx-model@7", ContractVersion.Current), (decided.ModelVersion, decided.ContractVersion));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("zqx-model")]
    [InlineData("zqx-model-7")]
    [InlineData("zqx-model@")]
    [InlineData("@7")]
    [InlineData("zqx@model@7")]
    [InlineData("zqx model@7")]
    [InlineData("zqx-model@7\n")]
    [InlineData("-zqx@7")]
    [InlineData("zqx@.7")]
    [InlineData("zqx+model@7")]
    [InlineData("zqxé@7")]
    [InlineData("zqx@٧")]
    [InlineData(LongerThanKept)]
    public void ModelTheAnswerGaveNoneOfOrOneTheItemCannotKeepIsNone(string? model)
    {
        var decided = DecidedMaterial.Decide(Conversation, Answered(model)).Decided!;

        Assert.Null(decided.ModelVersion);
    }

    [Theory]
    [InlineData("z@7")]
    [InlineData("Zqx_1.a-b@3.8.0-dev_1+c")]
    public void ModelInTheFormIsKeptWithTheSignsItAllows(string model)
    {
        var decided = DecidedMaterial.Decide(Conversation, Answered(model)).Decided!;

        Assert.Equal(model, decided.ModelVersion);
    }

    [Fact]
    public void ModelOfTheMostCharactersTheItemKeepsIsKept()
    {
        var model = "m@" + new string('1', 126);

        var decided = DecidedMaterial.Decide(Conversation, Answered(model)).Decided!;

        Assert.Equal(model, decided.ModelVersion);
    }

    [Fact]
    public void TextsAnalysedOneByOneByTheSameModelKeepIt()
    {
        var decided = DecidedMaterial.Decide(Conversation, [Text("zqx-model@7"), Text("zqx-model@7")]).Decided!;

        Assert.Equal(("zqx-model@7", ContractVersion.Current), (decided.ModelVersion, decided.ContractVersion));
    }

    [Fact]
    public void TextsAnalysedOneByOneByDifferentModelsKeepNoneOfThem()
    {
        var decided = DecidedMaterial.Decide(Conversation, [Text("zqx-model@7"), Text("zqx-model@8")]).Decided!;

        Assert.Null(decided.ModelVersion);
    }

    private static ItemRecognitionOutcome Answered(string? model) => ItemRecognitionOutcome.Analyzed(new ItemAnalysisResponse([], [], model));

    private static RecognitionOutcome Text(string model) => RecognitionOutcome.Analyzed(new AnalysisResponse([], model));
}
