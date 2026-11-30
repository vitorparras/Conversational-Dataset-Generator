using System.Reflection;
using Core.Persistence.Content.Writing;

namespace Core.Persistence.Tests.Content;

/// <summary>What the writer of the content offers outside the persistence (issue 913): a map of reversal is written with its item, never on its own by a caller outside.</summary>
public sealed class ContentWriterSurfaceTests
{
    [Fact]
    public void WriterOffersNoPublicWayToAddAReversalMapOnItsOwn()
    {
        var adding = typeof(ContentWriter).GetMethod(nameof(ContentWriter.AddReversalMapAsync), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        Assert.True(adding is { IsAssembly: true }, "AddReversalMapAsync must stay internal to the persistence.");
        Assert.False(
            Array.Exists(typeof(ContentWriter).GetMethods(), method => Array.Exists(method.GetParameters(), parameter => parameter.ParameterType == typeof(NewReversalMap))),
            "No public method of the writer takes a map of reversal.");
    }
}
