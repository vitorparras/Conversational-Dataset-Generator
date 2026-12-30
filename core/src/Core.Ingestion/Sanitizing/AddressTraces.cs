using System.Text.RegularExpressions;
using Core.Ingestion.Contracts.Residue;

namespace Core.Ingestion.Sanitizing;

/// <summary>
/// Finds, for the audit alone, the electronic address the step leaves, by the narrow rule of the decision 0119: what it takes by mistake holds the whole production, so it lets go the forms common text
/// is also written in, as "3@8.50" and "valeu!@zqx.oficial", which the architecture 006 lists.
/// </summary>
internal static class AddressTraces
{
    private const char Letter = 'x';

    // Not a generated expression and no time limit, for the reasons WrittenDates gives: it starts only where a stretch does, and no domain is read twice, since none holds an at sign.
    private static readonly Regex Traces = new(
        @"(?<!\S)\S*?[\p{L}0-9._%+-]@(?![vV]?[0-9]+\.)(?:[\p{L}0-9_-]+\.)+\p{L}{2}\S*", RegexOptions.CultureInvariant | RegexOptions.Compiled, Regex.InfiniteMatchTimeout);

    /// <summary>What is found is the whole stretch between spaces, so that no piece of the address stays when it is replaced.</summary>
    internal static IEnumerable<ResidueSpan> Find(string[] text)
    {
        List<int> positions = [.. Enumerable.Range(0, text.Length).Where(at => !IdentifierPoints.IsInvisible(text[at]))];
        var plain = string.Concat(positions.Select(at => PlainOf(text[at])));
        return Traces.Matches(plain).Select(match => new ResidueSpan(positions[match.Index], positions[match.Index + match.Length - 1] + 1, ResidueKind.Contact));
    }

    /// <summary>One character for each code point, so that a place in what the expression reads is a place in the text.</summary>
    private static char PlainOf(string point) => point switch
    {
        _ when IdentifierWords.IsAt(point) => '@',
        _ when IdentifierWords.IsDot(point) => '.',
        _ when IdentifierPoints.IsDigit(point) => '0',
        _ when point.Length > 1 && IdentifierPoints.IsWord(point) => Letter,
        _ => point[0],
    };
}
