using static Core.Export.Tests.ExportCase;

namespace Core.Export.Tests;

/// <summary>The digest is of what would leave, the readings and the counts of what stays out included: anything of it changes the digest, and nothing else does.</summary>
public sealed class ExportDigestTests
{
    private static readonly string Whole = Of(Standing).Digest!;

    public static TheoryData<string> Changes => ["code", "text", "readings", "condition", "out", "one more out", "stale spans", "version", "items", "category", "ratio"];

    [Theory]
    [MemberData(nameof(Changes))]
    public void AnyChangeInWhatWouldLeaveChangesTheDigest(string change)
    {
        var changed = Changed()[change];

        Assert.NotEqual(Whole, changed.Digest);
    }

    [Fact]
    public void OrderTheItemsAreReadInDoesNotChangeIt() => Assert.Equal(Whole, Of(Standing with { Items = [.. Standing.Items.Reverse()] }).Digest);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadingsAndReasonOfAnItemLeftOutChangeItAndItsTextDoesNot(bool emptied)
    {
        string? With(Func<ExportItem, ExportItem> change) => Of(ExportCase.With(0, item => change(item with { LeftOut = "zqx-motivo", IsEmptied = emptied }))).Digest;
        var before = Assert.IsType<string>(With(item => item));

        Assert.NotEqual(before, With(item => item with { ReadingsDigest = "outra" }));
        Assert.NotEqual(before, With(item => item with { LeftOut = "zqx-outro" }));
        Assert.Equal(before, With(item => item with { TextDigest = "outro" }));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ConditionOfAnItemLeftOutChangesItUnlessItWasEmptied(bool emptied, bool changes)
    {
        string? Under(string condition) => Of(With(0, item => item with { LeftOut = "zqx-motivo", IsEmptied = emptied, Condition = condition })).Digest;

        Assert.Equal(changes, Assert.IsType<string>(Under(Open)) != Under(Middle));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("zqx-motivo")]
    public void ItemLeftOutForItsConditionChangesItOnlyByItsAbsence(string? leftOut)
    {
        string? Without(string readings) =>
            Of(ExportCase.With(0, item => item with { Condition = Strict, ReadingsDigest = readings, LeftOut = leftOut }), new ExportRequest(Open, LeavesOut: true)).Digest;
        var absent = Of(Standing with { Items = [.. Standing.Items.Skip(1)] });

        Assert.Equal(Assert.IsType<string>(absent.Digest), Without("leituras-ZQX4"));
        Assert.Equal(absent.Digest, Without("outra"));
        Assert.NotEqual(Whole, absent.Digest);
    }

    [Fact]
    public void ItIsTheOneWorkedOutByHand()
    {
        var one = Standing with { Items = [Item("ZQX3", CategoryA) with { LeftOut = "zqx-vazio", IsEmptied = true }, Item("ZQX2", CategoryA) with { LeftOut = "zqx-motivo" }, Item("ZQX1", CategoryA)], StaleSpans = 3 };
        var expected = System.Security.Cryptography.SHA256.HashData("ZQX1\ttexto-ZQX1\tleituras-ZQX1\tzqx_aberta\nZQX2\tzqx-motivo\tleituras-ZQX2\tzqx_aberta\nZQX3\tzqx-vazio\tleituras-ZQX3\n3\nensaio-1\ncdg-dataset/1\n4\t2\t1"u8);

        Assert.Equal(Convert.ToHexStringLower(expected), Of(one).Digest);
    }

    private static Dictionary<string, ExportSelection> Changed() => new(StringComparer.Ordinal)
    {
        ["code"] = Of(With(0, item => item with { Code = "ZQX9" })),
        ["text"] = Of(With(0, item => item with { TextDigest = "outro" })),
        ["readings"] = Of(With(0, item => item with { ReadingsDigest = "outra" })),
        ["condition"] = Of(With(0, item => item with { Condition = Middle })),
        ["out"] = Of(With(0, item => item with { LeftOut = "zqx-motivo" })),
        ["one more out"] = Of(Standing with { Items = [.. Standing.Items, Item("ZQX5", CategoryA) with { LeftOut = "zqx-motivo" }] }),
        ["stale spans"] = Of(Standing with { StaleSpans = 1 }),
        ["version"] = Of(Standing with { Version = "ensaio-2", Versions = [VersionOf("ensaio-2")] }),
        ["items"] = Of(Standing, floors: Floors with { Items = 3 }),
        ["category"] = Of(Standing, floors: Floors with { PerCategory = 1 }),
        ["ratio"] = Of(Standing, floors: Floors with { Ratio = 2 }),
    };
}
