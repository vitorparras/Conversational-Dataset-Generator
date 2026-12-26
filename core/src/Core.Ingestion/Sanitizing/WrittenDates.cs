using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Core.Ingestion.Sanitizing;

/// <summary>Finds the dates written in the text, by their form, over a plain writing of it: no invisible character, lower case, and one sign for each kind of digit, dash, dot and slash.</summary>
internal static partial class WrittenDates
{
    private const string Slashes = "\u2215\u2044\uFF0F";
    private const string Dots = "\u00B7\u2022\u2024\u2027\u2219\u22C5\u3002\uFF0E";
    private const string Commas = "\u3001\uFF0C";
    private const string Colon = "\uFF1A";
    private const string BrailleBlank = "\u2800";

    /// <summary>What stands for a character no date is written with.</summary>
    private const char Other = '\uFFFD';

    private const string Day = "(?:3[01]|[12][0-9]|0?[1-9])[oa°ºª]?";
    private const string Month = "(?:1[0-2]|0?[1-9])";
    private const string FullDay = "(?:0[1-9]|[12][0-9]|3[01])";
    private const string FullMonth = "(?:0[1-9]|1[0-2])";
    private const string Year = "(?:1[89]|2[01])[0-9]{2}";
    private const string Mark = @"[-./|_\\]";

    /// <summary>One mark between two fields, with the spaces around it.</summary>
    private const string Split = $@"[ ]{{0,3}}{Mark}\s{{0,3}}";

    /// <summary>One or two marks, or spaces alone, which only a year of four digits makes a date.</summary>
    private const string Loose = $@"(?:[ ]{{0,3}}{Mark}{{1,2}}\s{{0,3}}|[ ]{{1,3}})";

    /// <summary>A digit, or the date already replaced, which keeps what was beside it read as it was.</summary>
    private const string Figure = @"(?:[0-9]|\[data\])";

    /// <summary>What makes the number before it an hour, a price or a quantity.</summary>
    private const string Unit = @"[ ]{0,2}(?:%|(?:h|hs|hrs?|horas?|min|minutos?|mil|real|reais|d[oó]lar|d[oó]lares|euros?|kg|km|anos)(?!\p{L}))";

    private const string Named = @"(?:janeiro|jan|fevereiro|fev|mar[cç]o|mar|abril|abr|maio|mai|junho|jun|julho|jul|agosto|ago|setembro|set|outubro|out|novembro|nov|dezembro|dez)(?!\p{L})";
    private const string Ones = "(?:um|dois|tr[eê]s|quatro|cinco|seis|sete|oito|nove)";
    private const string Teens = "(?:dezesseis|dezessete|dezoito|dezenove|dez|onze|doze|treze|quatorze|catorze|quinze)";
    private const string Tens = "(?:vinte|trinta|quarenta|cinquenta|sessenta|setenta|oitenta|noventa)";
    private const string DayInWords = $@"(?:primeiro|{Teens}|(?:vinte|trinta)(?:\s{{1,3}}e\s{{1,3}}{Ones})?|{Ones})";
    private const string YearInWords = $@"(?:dois\s{{1,3}}mil|mil\s{{1,3}}novecentos)(?:\s{{1,3}}(?:e\s{{1,3}})?(?:{Teens}|{Tens}|{Ones})(?!\p{{L}})){{0,2}}(?!\p{{L}})";

    /// <summary>The preposition between two fields, with what stands around it.</summary>
    private const string Of = $@"(?:\s|{Mark}){{0,4}}(?:de|do)(?:\s|{Mark}){{0,4}}";

    private const string ToMonth = $@"(?:{Of}|{Split}|[ ]{{0,3}})";

    /// <summary>The year after the name of a month; two digits after spaces alone make one only when the month is written whole or follows its day.</summary>
    private const string ToYear = $@"(?:(?:{Of}|(?:\s|,|{Mark}|['’]){{0,4}})(?:{Year}|{YearInWords})|(?:{Of}|[ ]{{0,3}}(?:{Mark}|['’])\s{{0,3}}){ShortYear})";
    private const string ShortYear = $@"[0-9]{{2}}(?![0-9]|[.,:/]{Figure}|{Unit})";

    /// <summary>The dates of three fields in numbers.</summary>
    private const string InThreeNumbers = $@"
        (?:{Day}{Loose}{Month}|{Month}{Loose}{Day}){Loose}{Year}
        | {Year}{Loose}(?:{Month}{Loose}{Day}|{Day}{Loose}{Month})
        | {Day}(?<odd>[,:;*~]){Month}\k<odd>{Year}
        | (?:{Day}[ ]{{0,3}}(?<mark>{Mark})\s{{0,3}}{Month}|{Month}[ ]{{0,3}}(?<mark>{Mark})\s{{0,3}}{Day})[ ]{{0,3}}\k<mark>\s{{0,3}}(?:[0-9]{{4}}|[0-9]{{2}}(?!{Unit}))";

    /// <summary>The dates of two fields in numbers: only the slash joins a day and a month of any width, since a dot or a dash also writes a decimal or a range.</summary>
    private const string InTwoNumbers = $@"
        {Day}[ ]{{0,3}}/\s{{0,3}}{Month}/(?:(?<year>{Year})[0-9]+|[0-9]+)
        | (?!24[ ]{{0,3}}/\s{{0,3}}7(?![0-9])){Day}[ ]{{0,3}}/\s{{0,3}}{Month}(?!h)
        | {FullMonth}/[0-9]{{2}}(?!{Unit})
        | (?<!{Figure}:|\p{{Sc}}[ ]{{0,2}})(?:(?<!{Figure}\.){FullDay}\.{FullMonth}(?!\.{Figure})|(?<!{Figure}-){FullDay}-{FullMonth}(?!-{Figure}))(?!:{Figure}|{Unit})
        | {Month}{Split}{Year}
        | {Year}{Split}{FullMonth}";

    /// <summary>The dates whose month is written by its name.</summary>
    private const string InWords = $@"
        (?:(?<![0-9]){Day}{ToMonth}|(?<!\p{{L}}){DayInWords}\s{{1,3}}de\s{{1,3}}){Named}(?:{ToYear}|[ ]{{1,3}}{ShortYear})?
        | (?<![0-9]){Year}{Split}{Named}(?:{Split}{Day})?
        | (?<!\p{{L}}){Named}(?:[ ]{{1,3}}{Day},?\s{{1,3}}{Year}|{ToYear}|(?<=\p{{L}}{{4}})[ ]{{1,3}}{ShortYear})";

    /// <summary>The spans of the dates; a superscript or circled digit is read once as a digit and once as the note glued to the date.</summary>
    internal static IEnumerable<IdentifierSpan> Find(string[] text) => [.. FindIn(text, notes: false), .. FindIn(text, notes: true)];

    private static IEnumerable<IdentifierSpan> FindIn(string[] text, bool notes)
    {
        var (plain, positions) = (new StringBuilder(text.Length), new List<int>(text.Length));
        for (var at = 0; at < text.Length; at++)
        {
            if (!IdentifierPoints.IsInvisible(text[at]))
            {
                _ = plain.Append(PlainOf(text[at], notes));
                positions.Add(at);
            }
        }

        return Written().Matches(plain.ToString()).Select(match => new IdentifierSpan(positions[match.Index], positions[LastOf(match, notes)] + 1, SanitizationMarker.Date));
    }

    /// <summary>The last character of the date: a digit after the four of the year is a note when the reading took notes for digits.</summary>
    private static int LastOf(Match match, bool notes)
    {
        Capture date = !notes && match.Groups["year"].Success ? match.Groups["year"] : match;
        return date.Index + date.Length - 1;
    }

    /// <summary>The one character that writes the code point plainly, so that the positions of the plain writing map back to the text.</summary>
    private static char PlainOf(string point, bool notes) => point switch
    {
        _ when IdentifierPoints.IsDigit(point) => notes && !char.IsDigit(point, 0) ? Other : (char)('0' + (int)CharUnicodeInfo.GetNumericValue(point, 0)),
        _ when char.IsLetter(point, 0) => point.Length == 1 ? char.ToLowerInvariant(point[0]) : Other,
        _ when IdentifierPoints.IsDash(point) => '-',
        _ when IdentifierPoints.IsBreak(point) => '\n',
        _ when char.IsWhiteSpace(point, 0) || point == BrailleBlank => ' ',
        _ when Slashes.Contains(point, StringComparison.Ordinal) => '/',
        _ when Dots.Contains(point, StringComparison.Ordinal) => '.',
        _ when Commas.Contains(point, StringComparison.Ordinal) => ',',
        Colon => ':',
        { Length: 1 } => point[0],
        _ => Other,
    };

    [GeneratedRegex($@"(?<![0-9])(?:{InThreeNumbers})(?![0-9])|(?<![0-9])(?:{InTwoNumbers})(?![0-9])|(?:{InWords})(?![0-9])", RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace | RegexOptions.ExplicitCapture)]
    private static partial Regex Written();
}
