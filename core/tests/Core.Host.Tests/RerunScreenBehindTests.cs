using Core.Host.Screens;
using Core.Persistence.Content.Rerun;

namespace Core.Host.Tests;

/// <summary>
/// How many items a rerun queues (issue 931): every item of a version other than the one in force, the ones with a map included, and of the version in force only the ones with no map.
/// </summary>
public sealed class RerunScreenBehindTests
{
    [Fact]
    public void RerunQueuesEveryItemOfAnotherVersionAndTheItemsInForceWithNoMap()
    {
        var situation = new RerunSituation([new VersionItems("zqx-versao-anterior", 3, 2), new VersionItems("zqx-versao-em-uso", 2, 1), new VersionItems(null, 1, 1)], null, null);

        Assert.Equal(5L, RerunScreen.Behind(situation, "zqx-versao-em-uso"));
    }
}
