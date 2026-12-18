using Core.Annotation;
using Core.Annotation.Suggesting;
using Core.Host.Marking;
using Core.Host.Screens;
using Core.Persistence.Content;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Core.Host.Tests.Annotation;

/// <summary>The loads of the form kept in memory: known until their term, to whom and for what they were served, and in the one desk the root builds with the mechanism chosen.</summary>
public sealed class MarkingFormsTests
{
    private static readonly ServedForm Served = new(1, 2, 3) { Suggestion = new Suggestion(["zqx-cat-a"], "zqx-cat-a"), Version = "zqx-versao" };

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void LoadIsKnownUntilItsTermAndNeverAfter()
    {
        var forms = new MarkingForms(clock);
        var load = forms.Issue(Served);

        clock.Advance(TimeSpan.FromHours(8) - TimeSpan.FromSeconds(1));
        var before = forms.Of(load, new ServedForm(1, 2, 3));
        clock.Advance(TimeSpan.FromSeconds(1));
        var after = forms.Of(load, new ServedForm(1, 2, 3));

        Assert.Equal(Served, before);
        Assert.Null(after);
    }

    [Theory]
    [InlineData(9, 2, 3)]
    [InlineData(1, 9, 3)]
    [InlineData(1, 2, 9)]
    public void LoadOfAnotherPersonDomainOrItemIsUnknown(long reader, int domain, long item)
    {
        var forms = new MarkingForms(clock);
        var load = forms.Issue(Served);

        Assert.Null(forms.Of(load, new ServedForm(reader, domain, item)));
    }

    [Fact]
    public void LoadOfAnItemIsUnknownForTheConversationOfTheSameNumber()
    {
        var forms = new MarkingForms(clock);
        var ofItem = forms.Issue(Served);
        var ofConversation = forms.Issue(new ServedForm(1, 2, null, 3));

        Assert.Null(forms.Of(ofItem, new ServedForm(1, 2, null, 3)));
        Assert.Null(forms.Of(ofConversation, new ServedForm(1, 2, 3)));
        Assert.NotNull(forms.Of(ofConversation, new ServedForm(1, 2, null, 3)));
    }

    [Fact]
    public void LoadOfAnItemServesTheMaterialItWasServedWithAndNoOther()
    {
        var forms = new MarkingForms(clock);
        var served = new ServedForm(1, 2, 3) { Clearance = 5, Material = 7 };
        var load = forms.Issue(served);

        var whole = forms.Of(load, new ServedForm(1, 2, null, 7));
        served.Read.Add([3, 4, 3]);

        Assert.Equal((null, 7L), (whole?.Item, whole?.Batch));
        Assert.Equal([3, 4], whole!.Read.Snapshot().Order());
        Assert.Null(forms.Of(load, new ServedForm(1, 2, null, 8)));
        Assert.Null(forms.Of(load, new ServedForm(9, 2, null, 7)));
        Assert.Null(forms.Of(load, new ServedForm(1, 2, null)));
    }

    [Fact]
    public void FormsOfThePersonOnTheItemShareTheOrderOfTheirSendings()
    {
        var forms = new MarkingForms(clock);
        ServedForm[] served = [new(1, 2, 3), new(1, 2, 3), new(1, 2, 4), new(9, 2, 3), new(1, 5, 3)];

        foreach (var form in served)
        {
            _ = forms.Issue(form);
        }

        Assert.Same(served[0].Read.Orders, served[1].Read.Orders);
        Assert.NotSame(served[0].Read.Orders, served[2].Read.Orders);
        Assert.NotSame(served[0].Read.Orders, served[3].Read.Orders);
        Assert.NotSame(served[0].Read.Orders, served[4].Read.Orders);
        Assert.Same(served[0].Read.Orders, forms.OrdersOf(new(1, 2, 3)));
        Assert.Null(forms.OrdersOf(new(1, 5, 4)));
    }

    [Fact]
    public void LoadPastTheLimitDropsTheOldestOfThePersonAlone()
    {
        var forms = new MarkingForms(clock);
        var another = new ServedForm(9, 2, 3);
        var ofAnother = forms.Issue(another);

        string[] loads = [.. Enumerable.Range(0, 101).Select(_ => forms.Issue(Served))];

        Assert.Equal([loads[0]], loads.Where(load => forms.Of(load, Served) is null));
        Assert.NotNull(forms.Of(ofAnother, another));
    }

    // What one had sent and was not kept is in the draft kept after it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DraftKeptIsHeldAtItsLevelByEveryLoadOfThePersonOnTheItem(bool whole)
    {
        var forms = new MarkingForms(clock);
        ServedForm[] held = [new(1, 2, 3), new(1, 2, 3)];
        ServedForm[] others = [new(9, 2, 3), new(1, 2, 9), new(1, 5, 3)];
        foreach (var served in held.Concat(others))
        {
            foreach (var level in (bool[])[false, true])
            {
                (served.Read.Of(level).Unkept, served.Read.Of(level).Support) = (true, "zqx-antes");
            }

            _ = forms.Issue(served);
        }

        forms.DraftHolds(new ServedForm(1, 2, 3), whole, "zqx-depois");

        Assert.All(held, served => Assert.Equal((false, "zqx-depois"), StateOf(served, whole)));
        Assert.All(held, served => Assert.Equal((true, "zqx-antes"), StateOf(served, !whole)));
        Assert.All(others, served => Assert.Equal((true, "zqx-antes"), StateOf(served, whole)));

        static (bool, string?) StateOf(ServedForm served, bool level) => (served.Read.Of(level).Unkept, served.Read.Of(level).Support);
    }

    // Once one form is recorded, no other goes on from the support of the draft that ended, nor any sending from what was sent of it, should the draft no longer be read.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DraftEndedLeavesTheFormGivenApartAsItWas(bool whole)
    {
        var forms = new MarkingForms(clock);
        ServedForm recorded = new(1, 2, 3);
        ServedForm other = new(1, 2, 3);
        foreach (var served in (ServedForm[])[recorded, other])
        {
            foreach (var level in (bool[])[false, true])
            {
                (served.Read.Of(level).Unkept, served.Read.Of(level).Support) = (true, "zqx-antes");
            }

            _ = forms.Issue(served);
        }

        foreach (var level in (bool[])[false, true])
        {
            _ = recorded.Read.Of(level).Order.Take(null, recorded.Read.Of(level), MarkingForm.Marked.Nothing with { Whole = level }, [7]);
        }

        forms.DraftEnded(new ServedForm(1, 2, 3), whole, recorded.Read);

        Assert.Equal((false, (string?)null), (other.Read.Of(whole).Unkept, other.Read.Of(whole).Support));
        Assert.Equal((true, false), (other.Read.Of(whole).Order.Last is null, other.Read.Of(!whole).Order.Last is null));
        Assert.Equal((true, "zqx-antes"), (recorded.Read.Of(whole).Unkept, recorded.Read.Of(whole).Support));
        Assert.All((ServedForm[])[recorded, other], served => Assert.Equal((true, "zqx-antes"), (served.Read.Of(!whole).Unkept, served.Read.Of(!whole).Support)));
    }

    [Fact]
    public async Task LoadNoLongerKnownRecordsNothing()
    {
        var forms = new MarkingForms(clock);
        var load = forms.Issue(Served);
        clock.Advance(TimeSpan.FromHours(8));

        var answer = await forms.RecordOnceAsync(load, Served, new AnnotationRow(2, 1, "zqx-versao", 3) { Scope = new(3, 3, false, 0) }, null, () => throw new InvalidOperationException("The load is expired."));

        Assert.Equal(new MarkingAnswer(AnnotationDefect.LoadRefused, null), answer);
    }

    [Theory]
    [InlineData("exercise", "exercicio-1")]
    [InlineData("none", null)]
    public void RootRegistersOneDeskWithTheMechanismOfTheConfiguration(string kind, string? version)
    {
        var services = new ServiceCollection().AddSingleton<TimeProvider>(clock).AddSingleton(new TaxonomiesInForce());
        CompositionRoot.AddMarking(services, new Dictionary<string, string> { ["Suggestion:Kind"] = kind });
        using var root = services.BuildServiceProvider();

        var desk = root.GetRequiredService<MarkingDesk>();

        Assert.Equal(version, desk.Mechanism.Version);
        Assert.Same(desk, root.GetRequiredService<MarkingDesk>());
    }
}
