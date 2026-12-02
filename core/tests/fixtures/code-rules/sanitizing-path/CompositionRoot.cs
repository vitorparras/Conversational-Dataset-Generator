namespace Zqx.Fixtures;

internal static class CompositionRoot
{
    internal static object Build(dynamic steps, dynamic boundaries) => new Sanitizer(steps, boundaries);
}
