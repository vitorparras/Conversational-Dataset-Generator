using System.Globalization;
using Core.Host.Marking;

namespace Core.Host.Tests.Annotation;

/// <summary>The pages kept of the sendings of a draft: up to a limit, the one silent for longest forgotten first.</summary>
public sealed class RecentPagesTests
{
    private readonly RecentPages<string, long> pages = new();

    [Fact]
    public void PageSilentForLongestIsForgottenBeyondTheLimit()
    {
        pages.Set("zqx-primeira", 1);
        pages.Set("zqx-segunda", 1);
        pages.Set("zqx-primeira", 2);

        SetOthers(RecentPages<string, long>.Limit - 1);

        Assert.True(pages.TryGetValue("zqx-primeira", out var said));
        Assert.Equal(2, said);
        Assert.False(pages.TryGetValue("zqx-segunda", out _));
        Assert.True(pages.TryGetValue("zqx-outra-0", out _));
    }

    [Fact]
    public void UpToTheLimitNoPageIsForgotten()
    {
        pages.Set("zqx-primeira", 1);

        SetOthers(RecentPages<string, long>.Limit - 1);

        Assert.True(pages.TryGetValue("zqx-primeira", out _));
    }

    [Fact]
    public void CopyIsNotChangedByWhatIsSaidAfter()
    {
        pages.Set("zqx-primeira", 1);
        var copy = pages.Copy();

        pages.Set("zqx-primeira", 2);

        Assert.Equal(1, copy["zqx-primeira"]);
    }

    private void SetOthers(int count)
    {
        foreach (var other in Enumerable.Range(0, count))
        {
            pages.Set(string.Create(CultureInfo.InvariantCulture, $"zqx-outra-{other}"), 1);
        }
    }
}
