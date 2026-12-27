using static Core.Export.Tests.ExportCase;

namespace Core.Export.Tests;

/// <summary>The limits of sufficiency: every one has to be declared and met, and the refusal says which was not and what was found.</summary>
public sealed class ExportFloorsTests
{
    [Fact]
    public void SetThatMeetsEveryLimitIsNotRefused()
    {
        var selection = Of(Standing);

        Assert.Empty(selection.Refusals);
        Assert.Equal(["ZQX1", "ZQX2", "ZQX3", "ZQX4"], selection.Items);
        Assert.Equal([new(CategoryA, 2), new(CategoryB, 2)], selection.Categories);
        Assert.Equal(1, selection.Ratio);
    }

    [Theory]
    [InlineData(null, null, null, "Items,PerCategory,Ratio")]
    [InlineData(null, 2, 1, "Items")]
    [InlineData(4, null, 1, "PerCategory")]
    [InlineData(4, 2, null, "Ratio")]
    public void NoFloorDeclaredIsARefusal(int? items, int? perCategory, int? ratio, string missing)
    {
        var refusal = OnlyRefusal(Of(Standing, floors: new ExportFloors(items, perCategory, ratio)));

        Assert.Equal(ExportRefusalKind.FloorNotDeclared, refusal.Kind);
        Assert.Equal(missing.Split(','), refusal.Names);
    }

    [Fact]
    public void EachFloorIsRefusedWithItsValue()
    {
        var uneven = With(1, item => item with { Categories = [CategoryB] });

        var refusals = Of(uneven, floors: new ExportFloors(5, 2, 2)).Refusals;

        Assert.Collection(
            refusals,
            total => Assert.Equal((ExportRefusalKind.TooFewItems, 4m, 5), (total.Kind, total.Measured, total.Limit)),
            category =>
            {
                Assert.Equal((ExportRefusalKind.TooFewInCategory, 1m, 2), (category.Kind, category.Measured, category.Limit));
                Assert.Equal([CategoryA], category.Names);
            },
            ratio => Assert.Equal((ExportRefusalKind.TooUneven, 3m, 2), (ratio.Kind, ratio.Measured, ratio.Limit)));
    }

    [Fact]
    public void ValueEqualToTheLimitIsAccepted()
    {
        var uneven = With(1, item => item with { Categories = [CategoryB] });

        Assert.Empty(Of(uneven, floors: new ExportFloors(4, 1, 3)).Refusals);
    }

    [Fact]
    public void NeverPrincipalCategoryIsCounted()
    {
        // The rule is told every category of the item, in the order of the version, and none is marked as the principal.
        var selection = Of(With(1, item => item with { Categories = [CategoryA, CategoryB] }));

        Assert.Equal([new(CategoryA, 2), new(CategoryB, 3)], selection.Categories);
    }

    [Fact]
    public void EmptyCategoryIsBelowTheFloor()
    {
        var one = Standing with { Items = [.. Standing.Items.Select(item => item with { Categories = [CategoryB] })] };

        var selection = Of(one, floors: new ExportFloors(4, 1, 1));

        Assert.Collection(
            selection.Refusals,
            empty => Assert.Equal((ExportRefusalKind.TooFewInCategory, 0m, 1, CategoryA), (empty.Kind, empty.Measured, empty.Limit, Assert.Single(empty.Names))),
            ratio => Assert.Equal((ExportRefusalKind.TooUneven, null, 1), (ratio.Kind, ratio.Measured, ratio.Limit)));
        Assert.Null(selection.Ratio);
    }

    [Fact]
    public void SumOfCategoriesIsDeclaredLargerThanTheTotal()
    {
        Assert.False(Of(Standing).CategoriesExceedItems);
        Assert.True(Of(With(0, item => item with { Categories = [CategoryA, CategoryB] })).CategoriesExceedItems);
    }
}
