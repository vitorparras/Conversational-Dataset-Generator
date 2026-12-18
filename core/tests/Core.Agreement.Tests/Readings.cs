namespace Core.Agreement.Tests;

/// <summary>The readings the tests of the measures are built from; the first category is the principal.</summary>
internal static class Readings
{
    public static ItemReading Of(long item, string person, params string[] categories) =>
        new(item, person, categories, categories[0], PrincipalDerived: false, FirstOccurrence: null);
}
