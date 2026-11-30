using System.Text;

namespace Core.Ingestion.Pseudonymizing;

/// <summary>
/// A name without its accents (decision 0060): a letter of the Latin blocks that decomposes into one base letter and marks becomes that letter, and a combining diacritical mark
/// written apart, U+0300 to U+036F, is dropped. Any other mark stays, as the vowel signs of other scripts, which the language service keeps too; beyond that, no equality with the
/// folding of the service is promised. The core runs with the invariant globalization, under which <see cref="string.Normalize(NormalizationForm)"/> decomposes nothing, so the letters
/// are kept here, taken from the decomposition of Unicode for U+00C0 to U+024F.
/// </summary>
internal static class NameFolding
{
    private const char CombiningFirst = '\u0300';

    private const char CombiningLast = '\u036F';

    private const string Accented =
        "ÀÁÂÃÄÅÇÈÉÊËÌÍÎÏÑÒÓÔÕÖÙÚÛÜÝàáâãäåçèéêëìíîïñòóôõöùúûüýÿĀāĂăĄąĆćĈĉĊċČčĎďĒēĔĕĖėĘęĚěĜĝĞğĠ"
        + "ġĢģĤĥĨĩĪīĬĭĮįİĴĵĶķĹĺĻļĽľŃńŅņŇňŌōŎŏŐőŔŕŖŗŘřŚśŜŝŞşŠšŢţŤťŨũŪūŬŭŮůŰűŲųŴŵŶŷŸŹźŻżŽžƠơƯưǍǎǏ"
        + "ǐǑǒǓǔǕǖǗǘǙǚǛǜǞǟǠǡǢǣǦǧǨǩǪǫǬǭǮǯǰǴǵǸǹǺǻǼǽǾǿȀȁȂȃȄȅȆȇȈȉȊȋȌȍȎȏȐȑȒȓȔȕȖȗȘșȚțȞȟȦȧȨȩȪȫȬȭȮȯȰȱȲȳ";

    private const string Plain =
        "AAAAAACEEEEIIIINOOOOOUUUUYaaaaaaceeeeiiiinooooouuuuyyAaAaAaCcCcCcCcDdEeEeEeEeEeGgGgG"
        + "gGgHhIiIiIiIiIJjKkLlLlLlNnNnNnOoOoOoRrRrRrSsSsSsSsTtTtUuUuUuUuUuUuWwYyYZzZzZzOoUuAaI"
        + "iOoUuUuUuUuUuAaAaÆæGgKkOoOoƷʒjGgNnAaÆæØøAaAaEeEeIiIiOoOoRrRrUuUuSsTtHhAaEeOoOoOoOoYy";

    /// <summary>The name with every accented letter of the Latin blocks as its base letter and no combining diacritical mark written apart; its case is kept.</summary>
    internal static string Folded(string name)
    {
        var folded = new StringBuilder(name.Length);
        foreach (var letter in name)
        {
            if (letter is >= CombiningFirst and <= CombiningLast)
            {
                continue;
            }

            var at = Accented.IndexOf(letter, StringComparison.Ordinal);
            _ = folded.Append(at < 0 ? letter : Plain[at]);
        }

        return folded.ToString();
    }
}
