namespace Core.Export.Tests;

/// <summary>A campaign ready to leave: two items of one category and two of the other, under conditions of three degrees, and limits it meets.</summary>
internal static class ExportCase
{
    internal const string Strict = "zqx_restrita";
    internal const string Middle = "zqx_media";
    internal const string Open = "zqx_aberta";
    internal const string CategoryA = "zqx-cat-a";
    internal const string CategoryB = "zqx-cat-b";
    internal const string Current = "ensaio-1";

    internal static readonly string[] Conditions = [Strict, Middle, Open];

    internal static readonly ExportFloors Floors = new(4, 2, 1);

    /// <summary>The whole campaign, under a contract that covers any condition.</summary>
    internal static readonly ExportRequest Whole = new(Strict, LeavesOut: false);

    internal static readonly ExportStanding Standing = new(
        Current, OpinionStanding.Ready, [Item("ZQX4", CategoryB), Item("ZQX2", CategoryA), Item("ZQX3", CategoryB), Item("ZQX1", CategoryA)])
    {
        Versions = [VersionOf(Current)],
        Shift = ShiftStanding.Kept,
        StepsWithoutACase = [],
    };

    internal static ExportItem Item(string code, params string[] categories) =>
        new(code, Open) { TextDigest = $"texto-{code}", ReadingsDigest = $"leituras-{code}", Categories = categories, Labels = [.. categories, "zqx-eixo/alto"] };

    internal static ExportVersion VersionOf(string name, string? digestOfB = "bb") =>
        new(name, [new(CategoryA, "aa"), new(CategoryB, digestOfB)], ["zqx-eixo/baixo", "zqx-eixo/alto"]) { HasText = true };

    /// <summary>The standing with the item at the place given changed.</summary>
    internal static ExportStanding With(int place, Func<ExportItem, ExportItem> change) =>
        Standing with { Items = [.. Standing.Items.Select((item, at) => at == place ? change(item) : item)] };

    internal static ExportSelection Of(ExportStanding standing, ExportRequest? request = null, ExportFloors? floors = null) =>
        ExportRule.Of(standing, request ?? Whole, Conditions, floors ?? Floors);

    internal static ExportRefusal OnlyRefusal(ExportSelection selection) => Assert.Single(selection.Refusals);
}
