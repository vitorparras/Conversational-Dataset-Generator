namespace Zqx.Fixtures;

internal static class NamesTheReasonsAndTheVersion
{
    internal const string Version = "ensaio-1";

    internal static readonly string[] Reasons = ["zqx-outro", "fora-da-taxonomia"];

    internal enum Reason
    {
        ZqxSemContexto,
    }

    // The word of the proof of the key, cdg-ensaio-1, is no version.
    internal static string Second => "zqx_segunda_1";
}
