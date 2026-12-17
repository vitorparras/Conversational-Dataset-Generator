using Core.Persistence.Content;
using Core.Persistence.Content.Writing;

namespace Core.Persistence.Tests.Content;

/// <summary>The entries of the map of an item as they are read once opened: the ones written, each back as it was, and none of a map written as none.</summary>
public sealed class MapEntryJsonTests
{
    [Fact]
    public void AMapWrittenAsNoneHasNoEntry() => Assert.Empty(MapEntryJson.Read("null"));

    [Fact]
    public void AnEntryWrittenIsReadBackAsItWas()
    {
        var written = new NewMapEntry("ZQXA-1", "zqx original", true, OccurrenceDestination.Pseudonymize);

        Assert.Equal([written], MapEntryJson.Read(MapEntryJson.Write([written])));
    }
}
