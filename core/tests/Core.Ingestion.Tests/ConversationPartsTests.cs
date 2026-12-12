using Core.Boundary.Text;

namespace Core.Ingestion.Tests;

/// <summary>The parts of a conversation accepted (issue 77, criterion 4): each carries its author and its rank in the order, and none is lost or merged.</summary>
public sealed class ConversationPartsTests
{
    private static readonly FormConference Conference = new(new TextBoundaries());

    private static ReadUnit Unit(string text, string author, int second, int? answers) => new(text, author, Units.First.AddSeconds(second), answers, []);

    private static IReadOnlyList<Message> Parts(params ReadUnit[] units) =>
        Assert.IsType<Conversation>(Conference.Confer(MaterialForm.Conversation, Units.Read(units)).Accepted).Messages;

    [Fact]
    public void EveryPartCarriesItsAuthorAndItsRankInTheOrderOfTheMoments()
    {
        var parts = Parts(Unit("TRES", "cai", 30, null), Unit("UM", "zqa", 10, null), Unit("DOIS", "zqb", 20, null));

        Assert.Equal(
            [("zqa", 0, "UM"), ("zqb", 1, "DOIS"), ("cai", 2, "TRES")],
            [.. parts.Select(part => (part.Author, part.Rank, part.Text))]);
    }

    [Fact]
    public void TheNumberOfPartsIsTheNumberOfMessagesReadEvenWhenTheyShareAuthorTextAndMoment()
    {
        var parts = Parts(Unit("IGUAL", "zqa", 5, null), Unit("IGUAL", "zqa", 6, null), Unit("IGUAL", "zqa", 7, null), Unit("IGUAL", "zqa", 7, 2));

        Assert.Equal(4, parts.Count);
        Assert.Equal([0, 1, 2, 3], [.. parts.Select(part => part.Rank)]);
    }

    [Fact]
    public void TheRankOfAPartIsItsIndexAndTheMessageAnsweredIsGivenByThePlaceOfThatMessage()
    {
        var parts = Parts(Unit("RESPOSTA", "zqb", 9, 1), Unit("PERGUNTA", "zqa", 4, null));

        Assert.Equal(
            [(0, "PERGUNTA", null), (1, "RESPOSTA", 0)],
            [.. parts.Select((part, index) => (part.Rank == index ? part.Rank : -1, part.Text, part.RepliesTo))]);
    }

    [Fact]
    public void TheAuthorOfAPartIsTheOneOfTheMessageItCameFromAndNeverTheOneOfTheNeighbour()
    {
        var parts = Parts(Unit("B", "zqb", 2, null), Unit("A", "zqa", 1, null), Unit("B2", "zqb", 3, 0));

        Assert.Equal(["zqa", "zqb", "zqb"], [.. parts.Select(part => part.Author)]);
    }
}
