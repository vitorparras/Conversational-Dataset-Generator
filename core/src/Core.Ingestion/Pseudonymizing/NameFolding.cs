using System.Text;
using Core.Boundary.Contracts;

namespace Core.Ingestion.Pseudonymizing;

/// <summary>
/// A name without its accents (decision 0060): a letter of the Latin blocks that decomposes into one base letter and marks becomes that letter, and a combining diacritical mark
/// written apart, U+0300 to U+036F, is dropped. Any other mark stays, as the vowel signs of other scripts, which the language service keeps too; beyond that, no equality with the
/// folding of the service is promised. The core runs with the invariant globalization, under which <see cref="string.Normalize(NormalizationForm)"/> decomposes nothing, so the letters
/// are kept here, taken from the decomposition of Unicode for U+00C0 to U+024F.
/// </summary>
internal static class NameFolding
{
    /// <summary>The accented letters of the Latin blocks.</summary>
    internal const string Accented =
        "ÀÁÂÃÄÅÇÈÉÊËÌÍÎÏÑÒÓÔÕÖÙÚÛÜÝàáâãäåçèéêëìíîïñòóôõöùúûüýÿĀāĂăĄąĆćĈĉĊċČčĎďĒēĔĕĖėĘęĚěĜĝĞğĠ"
        + "ġĢģĤĥĨĩĪīĬĭĮįİĴĵĶķĹĺĻļĽľŃńŅņŇňŌōŎŏŐőŔŕŖŗŘřŚśŜŝŞşŠšŢţŤťŨũŪūŬŭŮůŰűŲųŴŵŶŷŸŹźŻżŽžƠơƯưǍǎǏ"
        + "ǐǑǒǓǔǕǖǗǘǙǚǛǜǞǟǠǡǢǣǦǧǨǩǪǫǬǭǮǯǰǴǵǸǹǺǻǼǽǾǿȀȁȂȃȄȅȆȇȈȉȊȋȌȍȎȏȐȑȒȓȔȕȖȗȘșȚțȞȟȦȧȨȩȪȫȬȭȮȯȰȱȲȳ";

    /// <summary>The base letter of each accented letter, in the same order.</summary>
    internal const string Plain =
        "AAAAAACEEEEIIIINOOOOOUUUUYaaaaaaceeeeiiiinooooouuuuyyAaAaAaCcCcCcCcDdEeEeEeEeEeGgGgG"
        + "gGgHhIiIiIiIiIJjKkLlLlLlNnNnNnOoOoOoRrRrRrSsSsSsSsTtTtUuUuUuUuUuUuWwYyYZzZzZzOoUuAaI"
        + "iOoUuUuUuUuUuAaAaÆæGgKkOoOoƷʒjGgNnAaÆæØøAaAaEeEeIiIiOoOoRrRrUuUuSsTtHhAaEeOoOoOoOoYy";

    /// <summary>The combining diacritical marks written apart, U+0300 to U+036F.</summary>
    private static readonly HashSet<string> Combining = Enumerable.Range(0x0300, 0x0070).Select(code => char.ToString((char)code)).ToHashSet(StringComparer.Ordinal);

    /// <summary>Each accented letter of the Latin blocks and its base letter.</summary>
    private static readonly Dictionary<string, string> PlainOf =
        Accented.Zip(Plain).ToDictionary(pair => char.ToString(pair.First), pair => char.ToString(pair.Second), StringComparer.Ordinal);

    /// <summary>The name with every accented letter of the Latin blocks as its base letter and no combining diacritical mark written apart; its case is kept.</summary>
    /// <param name="name">The name to fold.</param>
    /// <param name="boundaries">Reads the name by code points.</param>
    internal static string Folded(string name, ITextBoundaries boundaries)
    {
        var folded = new StringBuilder(name.Length);
        foreach (var point in boundaries.CodePoints(name).Where(point => !Combining.Contains(point)))
        {
            _ = folded.Append(PlainOf.GetValueOrDefault(point, point));
        }

        return folded.ToString();
    }
}
