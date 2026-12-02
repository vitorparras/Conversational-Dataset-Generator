namespace Zqx.Fixtures;

internal sealed class Sanitizer
{
    internal static void Run(dynamic step, dynamic input) => _ = step.Edits(input);
}
