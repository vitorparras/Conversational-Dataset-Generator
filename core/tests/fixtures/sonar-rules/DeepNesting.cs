namespace SonarRules;

/// <summary>Control flow nested four levels deep, the finding of rule S134, which the default profile leaves off.</summary>
internal static class DeepNesting
{
    internal static int CountDown(int[] values)
    {
        var count = 0;
        foreach (var value in values)
        {
            if (value < 0)
            {
                while (count > 0)
                {
                    if (count % 2 == 0)
                    {
                        count--;
                    }

                    count--;
                }
            }

            count++;
        }

        return count;
    }
}
