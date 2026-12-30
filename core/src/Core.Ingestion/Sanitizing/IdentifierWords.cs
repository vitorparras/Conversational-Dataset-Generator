using System.Globalization;

namespace Core.Ingestion.Sanitizing;

/// <summary>
/// Finds the identifiers that hold letters, by their closed form, reading across invisible characters: the plate of a vehicle, old or of the common market, the physical address of a
/// device and the electronic address. A month abbreviation followed by a year, as "mar-2024", is a date and stays.
/// </summary>
internal static class IdentifierWords
{
    private const int MinimumTopLevel = 2;
    private const int MonthLetters = 3;
    private const int YearDigits = 4;

    /// <summary>The most digits a date starts with, those of a year.</summary>
    private const int DateStart = 4;

    // shortcut: how far a date or a unit glued to an address is read, so that a text of many addresses costs no more than its length; raise it when a corpus shows one written with more invisible characters.
    private const int DateReach = 32;

    /// <summary>The signs a local part holds besides letters and digits.</summary>
    private const string LocalSigns = "._%+-\uFF0E";

    /// <summary>The signs that join two words of a local part, as addresses in use do. The others the standard allows (RFC 5322, 3.2.3) split it, because common text glues words, dates and names with them.</summary>
    private const string InnerSigns = "&'\u2019\u00B4";

    /// <summary>What starts a label that writes in ASCII one of another script (RFC 5890, 2.3.2.1).</summary>
    private const string EncodedLabel = "xn--";

    /// <summary>What starts the numbered domain of the sixth version (RFC 5321, 4.1.3).</summary>
    private const string SixthVersion = "IPv6:";

    /// <summary>The most a numbered domain takes with its brackets, the longest of the sixth version and some invisible characters.</summary>
    private const int NumberedReach = 64;

    /// <summary>The month abbreviations, each between bars.</summary>
    private const string Months = "|JAN|FEV|MAR|ABR|MAI|JUN|JUL|AGO|SET|OUT|NOV|DEZ|";

    /// <summary>The forms read code point by code point: the old plate, the plate of the common market, both with or without a separator, and the physical address of a device.</summary>
    private static Func<string, bool>[][] Forms =>
    [
        [Letter, Letter, Letter, Digit, LetterOrDigit, Digit, Digit],
        [Letter, Letter, Letter, PlateSeparator, Digit, LetterOrDigit, Digit, Digit],
        [Hex, Hex, DeviceSeparator, Hex, Hex, DeviceSeparator, Hex, Hex, DeviceSeparator, Hex, Hex, DeviceSeparator, Hex, Hex, DeviceSeparator, Hex, Hex],
    ];

    /// <summary>The plates, the device addresses and the electronic addresses in the text, each as a contact or a document.</summary>
    internal static IEnumerable<IdentifierSpan> Find(string[] text)
    {
        var forms = Forms;
        for (var at = 0; at < text.Length; at++)
        {
            if (IdentifierPoints.IsInvisible(text[at]))
            {
                continue; // a form starts at a visible code point, and starting from each invisible one would read a long run of them once per position
            }

            foreach (var end in forms.Select(form => Matched(text, at, form)).Where(end => end > at && !IsMonthAndYear(text, at, end)))
            {
                yield return new IdentifierSpan(at, end, SanitizationMarker.Document);
            }

            if (IsAt(text[at]) && Address(text, at) is { } address)
            {
                yield return address;
            }
        }
    }

    private static bool Letter(string point) => IdentifierPoints.IsAsciiLetter(point);

    private static bool Digit(string point) => IdentifierPoints.IsDigit(point);

    private static bool LetterOrDigit(string point) => Letter(point) || Digit(point);

    private static bool Hex(string point) => IdentifierPoints.IsHex(point);

    private static bool PlateSeparator(string point) => point == "." || IdentifierPoints.IsDash(point);

    private static bool DeviceSeparator(string point) => point == ":" || IdentifierPoints.IsDash(point);

    /// <summary>Just past the last code point of the form, read from the position given across invisible characters and bounded on both sides; the position itself when it does not match.</summary>
    private static int Matched(string[] text, int start, Func<string, bool>[] form)
    {
        var at = start;
        foreach (var slot in form)
        {
            at = IdentifierPoints.Visible(text, at, 1);
            if (at >= text.Length || !slot(text[at++]))
            {
                return start;
            }
        }

        return Bounded(text, start - 1, -1) && Bounded(text, at, 1) ? at : start;
    }

    /// <summary>Whether the visible code point from the position given, in the direction given, is outside the text or neither a letter nor a digit.</summary>
    private static bool Bounded(string[] text, int at, int step)
    {
        at = IdentifierPoints.Visible(text, at, step);
        return at < 0 || at >= text.Length || !IdentifierPoints.IsWord(text[at]);
    }

    /// <summary>A month abbreviation and a year of this century or the last, the plate form a date takes.</summary>
    private static bool IsMonthAndYear(string[] text, int start, int end)
    {
        var visible = IdentifierPoints.VisibleText(text, start, end);
        return Months.Contains($"|{visible[..MonthLetters].ToUpperInvariant()}|", StringComparison.Ordinal) && visible[^YearDigits..] is ['1' or '2', '9' or '0', _, _];
    }

    /// <summary>
    /// The electronic address around the at sign: a local part of letters of any script, digits and the usual signs, and a domain of two labels or more whose last one is
    /// letters, or letters and then digits, the longest there is: what is glued to it stays, as the hour of "zqx@exemplo.invalid14h30". The at sign and the dot are also read in their other widths.
    /// </summary>
    private static IdentifierSpan? Address(string[] text, int at)
    {
        var start = LocalStart(text, at);
        if (start < at && NumberedEnd(text, at) is var numbered && numbered > at)
        {
            return new IdentifierSpan(start, numbered, SanitizationMarker.Contact);
        }

        var end = NameEnd(text, at, DomainEnd(text, at, IsDomain));
        return start < at && end > at ? new IdentifierSpan(start, RestEnd(text, end, DomainEnd(text, at, IsJoined)), SanitizationMarker.Contact) : null;
    }

    /// <summary>
    /// The start of the local part, read across the inner signs when none of them touches the at sign: one glued to it stays, with the address whole, for the audit. When the reading reaches the
    /// domain of another address, it goes back to the first inner sign after it.
    /// </summary>
    private static int LocalStart(string[] text, int at)
    {
        var (start, afterSign) = (at, at);
        for (var back = at - 1; back >= 0; back--)
        {
            if (IsLocal(text[back]))
            {
                start = back;
            }
            else if (start < at && InnerSigns.Contains(text[back], StringComparison.Ordinal))
            {
                afterSign = start;
            }
            else if (!IdentifierPoints.IsInvisible(text[back]))
            {
                return IsAt(text[back]) && afterSign < at ? afterSign : start;
            }
        }

        return start;
    }

    /// <summary>Just past the numbered domain between brackets, as in "zqx@[192.0.2.1]"; the at sign when there is none.</summary>
    private static int NumberedEnd(string[] text, int at)
    {
        var open = IdentifierPoints.Visible(text, at + 1, 1);
        if (open >= text.Length || text[open] != "[")
        {
            return at;
        }

        var close = Array.IndexOf(text, "]", open, Math.Min(NumberedReach, text.Length - open));
        if (close < 0)
        {
            return at;
        }

        var number = IdentifierPoints.VisibleText(text, open + 1, close);
        var isNumber = number.StartsWith(SixthVersion, StringComparison.OrdinalIgnoreCase)
            || (number.Split('.') is { Length: 4 } parts && parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit)));
        return isNumber ? close + 1 : at;
    }

    /// <summary>Just past the last letter or digit of the domain, which an ellipsis ends, its closing signs left out.</summary>
    private static int DomainEnd(string[] text, int at, Func<string, bool> kind)
    {
        var end = at + 1;
        while (end < text.Length && (kind(text[end]) || IdentifierPoints.IsInvisible(text[end])) && !IsEllipsis(text, end))
        {
            end++;
        }

        while (end > at + 1 && !IsAddressWord(text[end - 1]))
        {
            end--;
        }

        return end;
    }

    /// <summary>Just past the last label, before the limit, whose letters may close a name, with the digits after them unless these head a quantity; the at sign when none does.</summary>
    private static int NameEnd(string[] text, int at, int limit)
    {
        for (var (dot, end) = (LastDot(text, at, limit), limit); dot > at; (dot, end) = (LastDot(text, at, dot), dot))
        {
            var letters = NameLetters(text, dot, end);
            if (text[dot..letters].Count(IsLetter) >= MinimumTopLevel && (!text[letters..end].Any(IsLetter) || IsQuantity(text, letters)))
            {
                return Closed(text, at, letters, limit);
            }
        }

        return at;
    }

    /// <summary>
    /// Where the domain ends when it goes on from the name that ends at the position given, up to the limit: the letters of the last label of two or more, with the digits after them as in any name. So no
    /// piece of "zqx@sub.exemplo_zqx.invalid" or of "zqx@sub.exemplo.invalid2x" stays without the at sign the audit needs. The position itself when there is no such label.
    /// </summary>
    private static int RestEnd(string[] text, int end, int limit)
    {
        for (var (dot, labelEnd) = (LastRestDot(limit), limit); dot >= end; (dot, labelEnd) = (LastRestDot(dot), dot))
        {
            var letters = NameLetters(text, dot, labelEnd);
            if (text[dot..letters].Count(IsLetter) >= MinimumTopLevel)
            {
                return Past(text, letters, limit, IdentifierPoints.IsDigit) == limit ? BeforeDate(text, letters, limit) : letters;
            }
        }

        return end;

        int LastRestDot(int before) => Array.FindLastIndex(text, before - 1, before - end, IsAnyDot);
    }

    /// <summary>Just past the letters a label starts with, or past the whole label when it is an encoded one, whose letters and digits are one name.</summary>
    private static int NameLetters(string[] text, int dot, int end) =>
        IdentifierPoints.VisibleText(text, dot + 1, end).StartsWith(EncodedLabel, StringComparison.OrdinalIgnoreCase)
            ? DomainEnd(text, dot, point => IsAddressWord(point) || point == "-")
            : Past(text, dot + 1, end, IsLetter);

    private static int LastDot(string[] text, int at, int end) => Array.FindLastIndex(text, end - 1, end - 1 - at, IsDot);

    /// <summary>
    /// The end of the letters given, or of the digits after them when only these reach the limit; the at sign when a label is empty, or the domain starts as a version and goes on past the
    /// letters, as in "zqx@1.0.rc1".
    /// </summary>
    private static int Closed(string[] text, int at, int letters, int limit)
    {
        var labels = IdentifierPoints.VisibleText(text, at + 1, letters).Replace('\uFF0E', '.').Split('.');
        if (Array.Exists(labels, label => label.Length == 0) || (letters < limit && labels[0].TrimStart('v', 'V').All(char.IsDigit)))
        {
            return at;
        }

        return Past(text, letters, limit, IdentifierPoints.IsDigit) == limit ? BeforeDate(text, letters, limit) : letters;
    }

    /// <summary>Just past the last code point of the kind given, read from the position given across invisible characters; the position itself when there is none.</summary>
    private static int Past(string[] text, int from, int limit, Func<string, bool> kind)
    {
        var past = from;
        for (var at = from; at < limit && (kind(text[at]) || IdentifierPoints.IsInvisible(text[at])); at++)
        {
            past = kind(text[at]) ? at + 1 : past;
        }

        return past;
    }

    /// <summary>
    /// The end of the digits given, or where, among the last of them, a date begins that goes on past it, as in "zqx@exemplo.invalid12/03", so that the date leaves whole; or their start, when
    /// they are the head of an hour, a price, a quantity or a fraction, as in "zqx@exemplo.invalid14:30".
    /// </summary>
    private static int BeforeDate(string[] text, int digits, int end) =>
        Enumerable.Range(digits, end - digits).Where(at => IdentifierPoints.IsDigit(text[at])).TakeLast(DateStart)
            .Where(at => WrittenDates.Find(text[at..Math.Min(text.Length, at + DateReach)]).Exists(date => date.Start == 0 && date.End > end - at))
            .DefaultIfEmpty((IsKept(text, digits, end) && GoesOn(text, end)) || IsQuantity(text, digits) ? digits : end).First();

    /// <summary>A sign of an hour, a price or a fraction, of any width, with a digit after it.</summary>
    private static bool GoesOn(string[] text, int at) =>
        IdentifierPoints.Visible(text, at, 1) is var sign && sign < text.Length && WrittenDates.PlainOf(text[sign], notes: false) is ':' or ',' or '/'
            && IdentifierPoints.Visible(text, sign + 1, 1) is var next && next < text.Length && IdentifierPoints.IsDigit(text[next]);

    /// <summary>A number or a range, after a dash or not, with the unit of an hour, a price or a measure after it, as in "14h30", "50 reais" and "14-16h".</summary>
    private static bool IsQuantity(string[] text, int from)
    {
        var digits = Past(text, from, text.Length, point => point == "-");
        var first = Past(text, digits, text.Length, IdentifierPoints.IsDigit);
        var dash = IdentifierPoints.Visible(text, first, 1);
        var last = dash < text.Length && IdentifierPoints.IsDash(text[dash]) ? Past(text, dash + 1, text.Length, IdentifierPoints.IsDigit) : first;
        var end = last > dash + 1 ? last : first;
        return IsKept(text, digits, end)
            && (IdentifierNumbers.UnitAfter(text, end) || WrittenDates.UnitAfter(text[end..Math.Min(text.Length, end + DateReach)]));
    }

    /// <summary>Whether there are digits between the positions given, and fewer than the policy takes for an identifier, those of both ends of a range counted together.</summary>
    private static bool IsKept(string[] text, int from, int to) => text[from..to].Count(IdentifierPoints.IsDigit) is > 0 and < IdentifierNumbers.IdentifierDigits;

    /// <summary>A dot whose next visible code point is another.</summary>
    private static bool IsEllipsis(string[] text, int at) =>
        IsDot(text[at]) && IdentifierPoints.Visible(text, at + 1, 1) is var next && next < text.Length && IsDot(text[next]);

    /// <summary>A visible letter of any script, with the vowel signs some write beside it, or a digit.</summary>
    private static bool IsAddressWord(string point) => IsLetter(point) || (!IdentifierPoints.IsInvisible(point) && IdentifierPoints.IsWord(point));

    private static bool IsLetter(string point) =>
        !IdentifierPoints.IsInvisible(point) && (char.IsLetter(point, 0) || CharUnicodeInfo.GetUnicodeCategory(point, 0) == UnicodeCategory.SpacingCombiningMark);

    /// <summary>A visible sign outside ASCII, which some labels of a domain hold, as the middle dot.</summary>
    private static bool IsForeignSign(string point) => !char.IsAscii(point[0]) && !char.IsWhiteSpace(point, 0) && !IdentifierPoints.IsInvisible(point) && !IsAt(point);

    private static bool IsLocal(string point) => IsAddressWord(point) || LocalSigns.Contains(point, StringComparison.Ordinal);

    private static bool IsDomain(string point) => IsAddressWord(point) || IsDot(point) || point == "-";

    /// <summary>What a domain holds, or joins two pieces of one, as the low line and any sign outside ASCII do.</summary>
    private static bool IsJoined(string point) => IsDomain(point) || point == "_" || IsForeignSign(point);

    internal static bool IsDot(string point) => point is "." or "\uFF0E";

    /// <summary>A dot, or an ideographic full stop, which stands in the place of one in a domain.</summary>
    internal static bool IsAnyDot(string point) => IsDot(point) || point is "\u3002" or "\uFF61";

    internal static bool IsAt(string point) => point is "@" or "\uFF20" or "\uFE6B";
}
