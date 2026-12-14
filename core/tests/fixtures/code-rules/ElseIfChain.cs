using System.Diagnostics.CodeAnalysis;

namespace Fixtures;

internal static class Chain
{
    [SuppressMessage("Reliability", "S2583", Justification = "A sample of the rule on else-if chains: the last condition is always true on purpose, and the chain must stay as it is.")]
    public static string Sign(int value)
    {
        if (value > 0)
        {
            return "positive";
        }
        else if (value < 0)
        {
            return "negative";
        }
        else if (value == 0)
        {
            return "zero";
        }

        return "unknown";
    }
}
