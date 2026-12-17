using Core.Host.Marking;
using Core.Host.Screens;

namespace Core.Host.Tests.Annotation;

/// <summary>What one load of the form keeps of the two levels it marks, the item and the whole material of it, each with its draft and the order of its sendings.</summary>
public sealed class ReadItemsTests
{
    private static readonly MarkingForm.Marked OfItem = MarkingForm.Marked.Nothing with { Principal = "zqx-cat-a", Support = "7:1:0:3:1" };

    private static readonly MarkingForm.Marked OfMaterial = MarkingForm.Marked.Nothing with { Principal = "zqx-cat-b", Support = "7:2:4:9:1", Whole = true };

    private static readonly DraftOrder.Recordings None = new(null, null);

    private readonly ReadItems read = new();

    [Fact]
    public void PageShowsTheLevelOfWhatItIsGivenAndNothingOfTheOther()
    {
        read.Shows(OfItem);
        read.Shows(OfMaterial);

        Assert.True(read.Whole);
        Assert.Equal((OfMaterial, MarkingForm.Marked.Nothing), (read.Of(true).Showed, read.Of(false).Showed));
    }

    [Fact]
    public void FormGivenBackGoesOnFromBothLevelsOfThePageBefore()
    {
        var before = new ReadItems { Whole = true };
        (before.Of(false).Showed, before.Of(true).Showed) = (OfItem, OfMaterial);

        read.GoesOnFrom(before);

        Assert.True(read.Whole);
        Assert.Equal((OfItem, OfMaterial), (read.Of(false).Showed, read.Of(true).Showed));
    }

    [Fact]
    public void FormThatShowedSomethingAlreadyStaysAsItIs()
    {
        read.Shows(OfItem);

        read.GoesOnFrom(new ReadItems { Whole = true });

        Assert.False(read.Whole);
        Assert.Equal(OfItem, read.Of(false).Showed);
    }

    [Fact]
    public void FormOfAPageNotKnownShowedNothing()
    {
        read.GoesOnFrom(null);

        Assert.False(read.Whole);
        Assert.Equal((MarkingForm.Marked.Nothing, MarkingForm.Marked.Nothing), (read.Of(false).Showed, read.Of(true).Showed));
    }

    // The blocks the page does not show keep the pieces marked in them when the person changes the level.
    [Fact]
    public void PageThatChangesItsLevelTakesTheSupportOfTheOneItLeaves()
    {
        read.Shows(OfItem);

        Assert.Equal(OfItem, read.ShowedAt(whole: false));
        Assert.Equal(MarkingForm.Marked.Nothing with { Support = OfItem.Support }, read.ShowedAt(whole: true));
        read.Of(true).Showed = OfMaterial;
        Assert.Equal(OfMaterial with { Support = OfItem.Support }, read.ShowedAt(whole: true));
    }

    [Fact]
    public void PageThatShowedNothingYetHasNothingToTake()
    {
        Assert.Null(read.ShowedAt(whole: true));
        read.Of(true).Showed = OfMaterial;
        Assert.Equal(OfMaterial, read.ShowedAt(whole: true));
    }

    // One recording in another tab ends what its level showed, and nothing of the other.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecordingOfOneLevelEndsItsDraftAndLeavesTheOther(bool whole)
    {
        foreach (var (level, given) in new[] { (false, OfItem), (true, OfMaterial) })
        {
            read.Of(level).Order.Follow(None, drafted: false);
            _ = read.Of(level).Order.Take(new("zqx-pagina", level ? 2 : 1), read.Of(level), given, []);
            read.Of(level).Showed = given;
        }

        foreach (var level in (bool[])[false, true])
        {
            read.Of(level).Order.Follow(whole ? new(null, 5) : new(5, null), drafted: level != whole);
        }

        Assert.Null(read.Of(whole).Order.Last);
        Assert.Equal(MarkingForm.Marked.Nothing, read.Of(whole).Showed);
        Assert.Equal(whole ? OfItem : OfMaterial, read.Of(!whole).Order.Last?.Given);
        Assert.Equal(whole ? OfItem : OfMaterial, read.Of(!whole).Showed);
    }

    // The page loaded again does not know the level of the sending it waited for.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SendingAwaitedEndsWithTheRecordingOfItsLevel(bool whole)
    {
        var order = read.Of(whole).Order;
        order.Follow(None, drafted: false);

        read.Orders.Await(new("zqx-pagina", 1), None);
        order.Follow(whole ? new(null, 5) : new(5, null), drafted: false);

        Assert.True(order.Take(new("zqx-pagina", 1), read.Of(whole), whole ? OfMaterial : OfItem, []).Recorded);
    }

    [Fact]
    public void FormsThatShareTheSendingsShareThemAtEachLevel()
    {
        var other = new ReadItems { Orders = read.Orders };

        Assert.Same(read.Of(false).Order, other.Of(false).Order);
        Assert.Same(read.Of(true).Order, other.Of(true).Order);
        Assert.NotSame(read.Of(false).Order, read.Of(true).Order);
    }
}
