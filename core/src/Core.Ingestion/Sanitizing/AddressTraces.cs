using Core.Ingestion.Contracts.Residue;

namespace Core.Ingestion.Sanitizing;

/// <summary>
/// Finds, for the audit alone, whatever looks like an electronic address: something, an at sign and, before any space, a dot followed by a letter or digit (decision 0110). It takes common text too,
/// as "3@8.50": what it takes by mistake only holds the production, and the address it would let go does not come back.
/// </summary>
internal static class AddressTraces
{
    /// <summary>In one pass, since an expression would read again, from each at sign, a text of nothing but them. What is found is the whole stretch between spaces.</summary>
    internal static IEnumerable<ResidueSpan> Find(string[] text)
    {
        var (start, end, before) = (0, 0, string.Empty);
        var (hasAt, isFound) = (false, false);
        for (var at = 0; at < text.Length; at++)
        {
            if (IdentifierPoints.IsInvisible(text[at]))
            {
                continue;
            }

            if (char.IsWhiteSpace(text[at], 0))
            {
                if (isFound)
                {
                    yield return new ResidueSpan(start, end, ResidueKind.Contact);
                }

                (before, hasAt, isFound) = (string.Empty, false, false);
                continue;
            }

            start = before.Length == 0 ? at : start;
            isFound |= hasAt && IdentifierWords.IsDot(before) && IdentifierPoints.IsWord(text[at]);
            hasAt |= before.Length > 0 && IdentifierWords.IsAt(text[at]);
            (end, before) = (at + 1, text[at]);
        }

        if (isFound)
        {
            yield return new ResidueSpan(start, end, ResidueKind.Contact);
        }
    }
}
