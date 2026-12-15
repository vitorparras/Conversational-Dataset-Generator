using Core.Persistence.Content;

namespace Zqx.Fixtures;

internal static class ReadsAnnotations
{
    internal const string Query = "SELECT categories FROM content.annotation";

    internal static object Read(AnnotationLabel label) => label;
}
