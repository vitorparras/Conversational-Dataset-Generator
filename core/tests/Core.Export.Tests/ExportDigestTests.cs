using static Core.Export.Tests.ExportCase;

namespace Core.Export.Tests;

/// <summary>The digest is of what would leave: anything of it changes the digest, and nothing else does.</summary>
public sealed class ExportDigestTests
{
    private static readonly string Whole = Of(Standing).Digest!;

    public static TheoryData<string> Changes => ["code", "text", "readings", "condition", "out", "version", "items", "category", "ratio"];

    [Theory]
    [MemberData(nameof(Changes))]
    public void AnyChangeInWhatWouldLeaveChangesTheDigest(string change)
    {
        var changed = Changed()[change];

        Assert.NotEqual(Whole, changed.Digest);
    }

    [Fact]
    public void OrderTheItemsAreReadInDoesNotChangeIt() => Assert.Equal(Whole, Of(Standing with { Items = [.. Standing.Items.Reverse()] }).Digest);

    [Fact]
    public void WhatStaysOutDoesNotChangeIt()
    {
        var more = Item("ZQX5", CategoryA) with { LeftOut = "zqx-motivo" };

        Assert.Equal(Whole, Of(Standing with { Items = [.. Standing.Items, more], StaleSpans = 3 }).Digest);
    }

    [Fact]
    public void ItIsTheOneWorkedOutByHand()
    {
        var one = Standing with { Items = [Item("ZQX1", CategoryA)] };
        var expected = System.Security.Cryptography.SHA256.HashData("ZQX1\ttexto-ZQX1\tleituras-ZQX1\tzqx_aberta\nensaio-1\ncdg-dataset/1\n4\t2\t1"u8);

        Assert.Equal(Convert.ToHexStringLower(expected), Of(one).Digest);
    }

    private static Dictionary<string, ExportSelection> Changed() => new(StringComparer.Ordinal)
    {
        ["code"] = Of(With(0, item => item with { Code = "ZQX9" })),
        ["text"] = Of(With(0, item => item with { TextDigest = "outro" })),
        ["readings"] = Of(With(0, item => item with { ReadingsDigest = "outra" })),
        ["condition"] = Of(With(0, item => item with { Condition = Middle })),
        ["out"] = Of(With(0, item => item with { LeftOut = "zqx-motivo" })),
        ["version"] = Of(Standing with { Version = "ensaio-2", Versions = [VersionOf("ensaio-2")] }),
        ["items"] = Of(Standing, floors: Floors with { Items = 3 }),
        ["category"] = Of(Standing, floors: Floors with { PerCategory = 1 }),
        ["ratio"] = Of(Standing, floors: Floors with { Ratio = 2 }),
    };
}
