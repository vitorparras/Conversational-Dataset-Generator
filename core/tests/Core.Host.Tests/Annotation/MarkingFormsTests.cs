using Core.Annotation;
using Core.Annotation.Suggesting;
using Core.Host.Marking;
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

        Assert.Same(served[0].Read.Order, served[1].Read.Order);
        Assert.NotSame(served[0].Read.Order, served[2].Read.Order);
        Assert.NotSame(served[0].Read.Order, served[3].Read.Order);
        Assert.NotSame(served[0].Read.Order, served[4].Read.Order);
        Assert.Same(served[0].Read.Order, forms.OrderOf(new(1, 2, 3)));
        Assert.Null(forms.OrderOf(new(1, 5, 4)));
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
    [Fact]
    public void DraftKeptIsHeldByEveryLoadOfThePersonOnTheItem()
    {
        var forms = new MarkingForms(clock);
        ServedForm[] held = [new(1, 2, 3), new(1, 2, 3) { Read = new ReadItems { Unkept = true } }];
        ServedForm[] others = [new(9, 2, 3), new(1, 2, 9), new(1, 5, 3)];
        foreach (var served in held.Concat(others))
        {
            served.Read.Support = "zqx-antes";
            _ = forms.Issue(served);
        }

        forms.DraftHolds(new ServedForm(1, 2, 3), "zqx-depois");

        Assert.All(held, served => Assert.Equal((false, "zqx-depois"), (served.Read.Unkept, served.Read.Support)));
        Assert.All(others, served => Assert.Equal("zqx-antes", served.Read.Support));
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
