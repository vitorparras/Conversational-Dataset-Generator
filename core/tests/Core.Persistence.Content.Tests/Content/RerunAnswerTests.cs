using Core.Persistence.Content.Rerun;

namespace Core.Persistence.Tests.Content;

/// <summary>What the domain made of an item rerun: the texts produced are no refusal, and no texts at all is the refusal of an item whose destinations were never decided.</summary>
public sealed class RerunAnswerTests
{
    [Fact]
    public void TextsProducedAreNoRefusal()
    {
        var produced = RerunCase.Rerunning("texto sanitizado zqx")(new RerunSource(RerunCase.Raw, null, null, null));

        var answer = RerunAnswer.Of(produced);

        Assert.Equal((produced, (RerunRefusal?)null), (answer.Produced, answer.Refusal));
    }

    [Fact]
    public void NoTextsAreTheRefusalOfAnItemNeverDecided()
    {
        var answer = RerunAnswer.Of(null);

        Assert.Equal(((Resanitized?)null, (RerunRefusal?)RerunRefusal.Undecided), (answer.Produced, answer.Refusal));
    }
}
