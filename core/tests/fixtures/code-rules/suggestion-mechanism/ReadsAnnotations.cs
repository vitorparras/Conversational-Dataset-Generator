using Core.Persistence.Content;

namespace Zqx.Fixtures;

internal static class ReadsAnnotations
{
    internal const string Query = "SELECT categories FROM content.annotation";

    internal static object Read(AnnotationLabel label) => label;

    internal static string Of(long item) => $"SELECT categories FROM content.annotation WHERE item_id = {item}";
}
