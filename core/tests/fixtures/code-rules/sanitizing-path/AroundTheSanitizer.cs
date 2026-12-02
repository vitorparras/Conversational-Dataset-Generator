namespace Zqx.Fixtures;

internal static class AroundTheSanitizer
{
    internal static void Run(dynamic step, dynamic input, dynamic steps, dynamic boundaries)
    {
        var edits = step.Edits(input);
        var sanitizer = new Sanitizer(steps, boundaries);
        var named = new Core.Ingestion.Sanitizing.Sanitizer(steps, boundaries);
    }
}
