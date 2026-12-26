using static Core.Export.Tests.ExportCase;

namespace Core.Export.Tests;

/// <summary>The condition of the set is the strictest among what leaves, and what the contract does not cover refuses the whole, or stays out when asked.</summary>
public sealed class ExportConditionTests
{
    [Theory]
    [InlineData(Middle, Middle)]
    [InlineData(Strict, Strict)]
    [InlineData(null, Strict)]
    [InlineData(Open, Open)]
    public void StrictestConditionRules(string? ofOne, string expected) => Assert.Equal(expected, Of(With(0, item => item with { Condition = ofOne })).Condition);

    [Fact]
    public void MaterialStricterThanTheContractRefusesNamingItsConditions()
    {
        var mixed = With(0, item => item with { Condition = null });
        mixed = mixed with { Items = [.. mixed.Items.Select(item => item.Code == "ZQX1" ? item with { Condition = Middle } : item)] };

        var refusal = OnlyRefusal(Of(mixed, new ExportRequest(Open, LeavesOut: false)));

        Assert.Equal((ExportRefusalKind.ConditionNotCovered, 2m), (refusal.Kind, refusal.Measured));
        Assert.Equal([Middle, Strict], refusal.Names);
    }

    [Fact]
    public void RefusalNamesNoOrigin()
    {
        var refusal = OnlyRefusal(Of(With(0, item => item with { Condition = Strict }), new ExportRequest(Open, LeavesOut: false)));

        // It says which condition and how many items, and not which ones, since a code leads to its material.
        Assert.Equal([Strict], refusal.Names);
        Assert.Empty(refusal.Details);
    }

    [Fact]
    public void MaterialAsStrictAsTheContractIsCovered() => Assert.Empty(Of(With(0, item => item with { Condition = Middle }), new ExportRequest(Middle, LeavesOut: false)).Refusals);

    [Fact]
    public void MaterialLeftOutIsCountedAndTheRestIsMeasuredAlone()
    {
        var selection = Of(With(0, item => item with { Condition = Strict }), new ExportRequest(Middle, LeavesOut: true), new ExportFloors(4, 1, 2));

        Assert.Equal(["ZQX1", "ZQX2", "ZQX3"], selection.Items);
        Assert.Equal([new(ExportItem.Stricter, 1)], selection.LeftOut);
        Assert.Equal(Open, selection.Condition);
        Assert.Equal((ExportRefusalKind.TooFewItems, 3m), (OnlyRefusal(selection).Kind, OnlyRefusal(selection).Measured));
    }

    [Fact]
    public void ConditionAndLimitsAreToldTogether()
    {
        var selection = Of(With(0, item => item with { Condition = Strict }), new ExportRequest(Open, LeavesOut: false), new ExportFloors(5, 2, 1));

        Assert.Equal([ExportRefusalKind.ConditionNotCovered, ExportRefusalKind.TooFewItems], selection.Refusals.Select(refusal => refusal.Kind));
    }

    [Fact]
    public void ConditionTheInstallationDoesNotKnowIsCoveredByNoContract()
    {
        var refusal = OnlyRefusal(Of(With(0, item => item with { Condition = "zqx_outra" }), new ExportRequest(Strict, LeavesOut: false)));

        Assert.Equal(ExportRefusalKind.ConditionNotCovered, refusal.Kind);
        Assert.Equal(["zqx_outra"], refusal.Names);
    }

    [Fact]
    public void ContractUnderAnUnknownConditionIsNotJudged() => Assert.Throws<ArgumentException>(() => Of(Standing, new ExportRequest("zqx_outra", LeavesOut: false)));
}
