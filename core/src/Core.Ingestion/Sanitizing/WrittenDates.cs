using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Core.Ingestion.Sanitizing;

/// <summary>Finds the dates written in the text, by their form, over a plain writing of it: no invisible character, lower case, and one sign for each kind of digit, dash, dot and slash.</summary>
internal static class WrittenDates
{
    private const string Slashes = "\u2215\u2044\u29F8\u2571\uFF0F";
    private const string Dots = "\u00B7\u2022\u2024\u2027\u2219\u22C5\u3002\u30FB\uFE52\uFF0E\uFF65";
    private const string Dashes = "\u02D7\u2500";
    private const string Bars = "\u00A6\u2502\uFF5C";
    private const string Commas = "\u3001\uFF0C";
    private const string Colon = "\uFF1A";
    private const string BrailleBlank = "\u2800";

    /// <summary>What stands for a character no date is written with.</summary>
    private const char Other = '\uFFFD';

    /// <summary>How far a letter of full width stands from the plain one.</summary>
    private const int FullWidth = 0xFEE0;

    private const int MostReads = 16;

    private const string Day = @"(?:3[01]|[12][0-9]|0?[1-9])(?:[ ]?\.?[°ºª]|[oa](?!\p{L}))?";
    private const string Month = "(?:1[0-2]|0?[1-9])";
    private const string FullDay = "(?:0[1-9]|[12][0-9]|3[01])";
    private const string FullMonth = "(?:0[1-9]|1[0-2])";
    private const string Year = "(?:1[89]|2[01])[0-9]{2}";
    private const string Mark = @"[-./|_\\]";

    /// <summary>One mark between two fields, with the spaces around it.</summary>
    private const string Split = $@"[ ]{{0,3}}{Mark}\s{{0,3}}";

    /// <summary>One or two marks, or spaces and line breaks alone, which only a year of four digits makes a date.</summary>
    private const string Loose = $@"(?:[ ]{{0,3}}{Mark}{{1,2}}\s{{0,3}}|\s{{1,3}})";

    private const string Hours = @"[ ]{0,2}(?:h|hs|hrs?|horas?|min|minutos?)(?!\p{L})";

    /// <summary>What makes the number before it an hour, a price or a quantity.</summary>
    private const string Unit = $@"(?:{Hours}|[ ]{{0,2}}(?:%|r?\p{{Sc}}(?![ ]{{0,2}}[0-9])|(?:mil|real|reais|d[oó]lar(?:es)?|euros?|centavos|brl|usd|eur|pilas?|contos?|k?g|[kmgt]b|graus|[ckm]?m|ml|l|litros|metros|dias|semanas|meses|anos)(?!\p{{L}})))";

    private const string Currency = @"(?:\p{Sc}|(?<!\p{L})(?:brl|usd|eur))[ ]{0,3}[-:]?[ ]{0,3}";
    private const string Whole = "(?:[0-9.]{1,7}[.,])?";

    /// <summary>What makes the fraction after it a price, or the cents of one, when the sign is not of the number before it.</summary>
    private const string Priced = $"(?<![0-9][ ]{{0,3}}(?:r|us)?){Currency}{Whole}";

    /// <summary>What makes the number after it a price, also when it closes a range of prices.</summary>
    private const string PricedRange = $"{Currency}(?:[0-9.,]{{1,9}}[ ]{{0,3}}[-/a][ ]{{0,3}})?{Whole}";

    /// <summary>What makes the number after it an hour.</summary>
    private const string At = @"(?<!\p{L})(?:[aà]s|das|pelas)[ ]{1,3}";

    /// <summary>What makes the number after it the hour that closes a range, as in "das 8 a 10.12".</summary>
    private const string AtRange = $@"{At}(?<=das[ ]{{1,3}})(?:2[0-4]|[01]?[0-9])(?:[.:h][0-9]{{0,2}})?(?:[ ]{{1,3}}a[ ]{{1,3}}|[-/])";

    /// <summary>What is no hour even after "às" or "das": a day past the hours, or the first day of a range that ends in another date.</summary>
    private const string NoHour = $@"(?=(?:2[5-9]|3[01])|{FullDay}(?:\.{FullMonth}(?:[ ]{{1,3}}(?:a|[aà]s|at[eé])[ ]{{1,3}}|[ ]{{0,3}}-[ ]{{0,3}})(?:2[5-9]|3[01])\.|-{FullMonth}[ ]{{1,3}}(?:a|at[eé])[ ]{{1,3}}{FullDay}-){FullMonth}(?![0-9]))";

    /// <summary>What keeps the number after it from being the minutes of an hour, which it is after a colon unless the number before the colon closes another date.</summary>
    private const string NoMinutes = @"(?<![0-9]h|(?<![0-9][\s*]{0,4}/[\s*]{0,4}[0-9]?)[0-9]:)(?!(?<=[0-9]:)[0-9]{1,2}[\s*]{0,4}/[\s*]{0,4}[0-9]{1,2}:[0-9]{2}(?![0-9]|[\s*]{0,4}/))";

    /// <summary>What makes the number after it the decimals of another, which it is after a comma or a dot unless the number before them closes another date.</summary>
    private const string Tenths = @"(?<![-/][\s*]{0,4}[0-9]?)[0-9][.,]";

    /// <summary>What closes a range of hours without "das", as in "8/18:30", and no second date after a colon.</summary>
    private const string EndingHour = @"(?:(?<=[01][0-9]|2[0-3]):[0-5][0-9](?![0-9]|[\s*]{0,4}/))";

    /// <summary>What makes the number before it the whole part of a price or a quantity.</summary>
    private const string Decimals = $"(?:,[0-9]{{2}}(?!{Hours}){Unit})";

    /// <summary>What makes the fraction before it a price or a quantity, without the words that also go on with the sentence.</summary>
    private const string FractionUnit = $"(?:(?![ ]{{0,2}}(?:real|pila|conto)){Unit}|(?<=,[0-9]{{2}}/[0-9]{{2}}){Decimals})";

    /// <summary>The same beside a day and a month, where a word of time or "mil" may also go on with the sentence.</summary>
    private const string DayMonthUnit = $@"(?:(?![ ]{{0,2}}(?:mil|dias|semanas|meses|anos)(?!\p{{L}})){FractionUnit})";

    /// <summary>What closes a range of hours, as in "das 8/9:30".</summary>
    private const string Minutes = @"(?:(?<=(?<!\p{L})(?:[aà]s|das|pelas)[ ]{1,3}[0-9]{1,2}[ ]{0,3}/[ ]{0,3}[0-9]{1,2}):[0-9]{2})";
    private const string PartOfDay = @"[ ]{1,3}da[ ]{1,3}(?:manh[aã]|tarde|noite|madrugada)";

    private const string Named = @"(?:janeiro|jan|fevereiro|fev|mar[cç]o|mar|abril|abr|maio|mai|junho|jun|julho|jul|agosto|ago|setembro|set|outubro|out|novembro|nov|dezembro|dez)(?!\p{L})";
    private const string Ones = "(?:um|dois|tr[eê]s|quatro|cinco|seis|sete|oito|nove)";
    private const string Teens = "(?:dezesseis|dezessete|dezoito|dezenove|dez|onze|doze|treze|quatorze|catorze|quinze)";
    private const string Tens = "(?:vinte|trinta|quarenta|cinquenta|sessenta|setenta|oitenta|noventa)";
    private const string DayInWords = $@"(?<!\p{{L}})(?:primeiro|{Teens}|(?:vinte|trinta)(?:[-\s]{{1,3}}(?:e[-\s]{{1,3}})?{Ones})?|{Ones})";
    private const string MonthInWords = $"(?:{Ones}|dez|onze|doze)";

    /// <summary>What stands around the preposition between two fields.</summary>
    private const string Around = $@"(?:\s|{Mark}|[*~()]){{0,4}}";
    private const string Of = $@"{Around}(?:de|do)(?:\s{{1,3}}(?:m[eê]s|ano)(?:\s{{1,3}}de)?)?{Around}";
    private const string ToMonth = $@"(?:(?:[ ]{{1,3}}dias(?=[ ]{{1,3}}do[ ]{{1,3}}m[eê]s))?{Of}|{Split}|[ (]{{0,3}})";

    /// <summary>The year in words, which is none when it goes on as an amount.</summary>
    internal const string YearInWords = $@"(?>(?:dois\s{{1,3}}mil|mil\s{{1,3}}novecentos)(?:\s{{1,3}}(?:e\s{{1,3}})?(?:{Teens}|{Tens}|{Ones})(?!\p{{L}})){{0,2}})(?!\p{{L}}|{Unit}|\s{{1,3}}e\s{{1,3}}(?:cem|cento|\p{{L}}{{2,7}}entos))";
    private const string LongYear = $"(?:{Year}(?![0-9])|{YearInWords})";
    private const string ShortYear = $@"[0-9]{{2}}(?![0-9]|[.,:/][0-9]|{Unit}|{PartOfDay})";
    private const string SpacedYear = $@"[ ]{{1,3}}(?!{FullDay}{ToMonth}{Named}){ShortYear}";
    private const string ShortYearInWords = $@"(?>{Tens}(?:\s{{1,3}}e\s{{1,3}}{Ones})?)(?!\p{{L}}|{Unit})";

    /// <summary>What begins at two digits and is another date, whose day or month they are, and not the year of the month before them.</summary>
    private const string OtherDate = $@"(?:{FullDay}{ToMonth}{Named}|{FullDay}{Of}(?:{Month}(?![0-9])|{MonthInWords}(?!\p{{L}}))|{FullMonth}(?:{Of}|{Split}){Year}|{FullDay}[ ]{{1,3}}{Month}[ ]{{1,3}}{Year}|{FullDay}[ ]{{0,3}}(?<own>[-.|_\\])\s{{0,3}}{Month}[ ]{{0,3}}\k<own>\s{{0,3}}(?:[0-9]{{4}}|[0-9]{{2}}(?!{Unit}))(?![0-9])|{FullDay}[\s*]{{0,4}}/[\s*]{{0,4}}{Month}(?![0-9]|{DayMonthUnit})|{FullDay}(?:[ ]{{0,3}}(?:[-|_\\]|--|//)[ ]{{0,3}}|\.|[ ]\.[ ]){FullMonth}(?![0-9]|[ ]{{0,3}}/[ ]{{0,3}}[0-9]))";

    /// <summary>The year after the name of a month.</summary>
    private const string ToYear = $@"(?:(?:{Of}|(?:\s|{Mark}|[,:*~()'’]){{0,4}}){LongYear}|(?:{Of}|[ ]{{0,3}}(?:{Mark}|['’])\s{{0,3}})(?!{FullDay}{Of}{Named}){ShortYear}|{Of}{ShortYearInWords})";

    /// <summary>The minutes of an hour, apart from the date after them, as in "14:30 - 12 - 03" and "14:30 3/2024".</summary>
    private const string MinutesApart = $@"(?:(?<=[0-9][:h])[0-5][0-9][ ]{{1,3}}(?:(?:[-/|][ ]{{1,3}})?{Month}{Split}{Year}|[-/|][ ]{{1,3}}(?:{FullDay}[-/|][0-9]{{2}}|{FullDay}{Apart}{FullMonth}|{FullMonth}{Apart}[0-9]{{2}})))";
    private const string Apart = "[ ]{0,3}[-/|][ ]{0,3}";

    /// <summary>The dates of three fields in numbers.</summary>
    private const string InThreeNumbers = $@"
        (?:{Day}{Loose}{Month}|{Month}{Loose}{Day}){Loose}{Year}
        | {Year}{Loose}(?:{Month}{Loose}{Day}|{Day}{Loose}{Month})
        | {Day}(?<odd>[ ]{{0,2}}[/,:;*~+=()'’#x]{{1,3}}[ ]{{0,2}}){Month}\k<odd>{Year}
        | (?:{Day}[ ]{{0,3}}(?<mark>{Mark})\s{{0,3}}{Month}|{Month}[ ]{{0,3}}(?<mark>{Mark})\s{{0,3}}{Day})[ ]{{0,3}}\k<mark>\s{{0,3}}(?:[0-9]{{4}}|[0-9]{{2}}(?!{Unit}))";

    /// <summary>The dates of two fields in numbers: only the slash joins a day and a month of any width, since a dot or a dash also writes a decimal, an hour or a range.</summary>
    private const string InTwoNumbers = $@"
        (?!24/7/365){Day}[ ]{{0,3}}/\s{{0,3}}{Month}/[0-9]+
        | {NoMinutes}(?<!{Priced})(?!24[\s*]{{0,4}}/[\s*]{{0,4}}7(?![0-9])){Day}[\s*]{{0,4}}/[\s*]{{0,4}}{Month}(?!{DayMonthUnit}|{Minutes})
        | {NoMinutes}(?<!{Priced}){FullMonth}/[0-9]{{2}}(?!{FractionUnit}|{Minutes})
        | {NoMinutes}(?<!{Priced}|{Tenths}){Month}[\s*]{{0,4}}/[\s*]{{0,4}}(?!{OtherDate})[0-9]{{2}}(?!{FractionUnit}|{Minutes}|{EndingHour})
        | (?<![0-9][:h]|{PricedRange})(?:(?<![0-9]\.)(?:{NoHour}|(?<!{At}|{AtRange})){FullDay}(?:\.|[ ]\.[ ]){FullMonth}|(?<![0-9][-.])(?:{NoHour}|(?<!{At})){FullDay}[ ]{{0,3}}-[ ]{{0,3}}{FullMonth})(?!\.[0-9]|:[0-9]{{1,2}}(?![0-9h])|{Decimals}|{Unit}|{PartOfDay})
        | {FullDay}(?:[ ]{{0,3}}[|_\\][ ]{{0,3}}|//|--){FullMonth}
        | (?<![0-9][-.:h]|{Tenths}|{At}|{AtRange}|{PricedRange}){FullMonth}(?:[ ]{{0,3}}[-|_\\][ ]{{0,3}}|//|--)(?!{OtherDate})[0-9]{{2}}(?![-.][0-9]|:[0-9]{{1,2}}(?![0-9h])|,[0-9]{{2}}(?!{Hours}|[0-9]|[ ]{{0,3}}[-/])|{Unit}|{PartOfDay})
        | (?<![0-9][.,])(?:{Day}{Of})?{Month}{Of}{Year}
        | {Month}{Split}{Year}
        | {Year}(?:{Split}{FullMonth}|/{Month})";

    /// <summary>The dates with a field in words, or whose numbers are joined as they are spoken.</summary>
    private const string InWords = $@"
        (?:(?<![0-9]){Day}{ToMonth}|{DayInWords}(?:{Of}|[ ]{{0,3}}[-/]\s{{0,3}})){Named}(?:{ToYear}|{SpacedYear})?
        | (?:(?<![0-9]){Day}{Of}|{DayInWords}(?:{Of}|[ ]{{0,3}}/\s{{0,3}}))(?:{Month}(?![0-9]|[oa](?!\p{{L}})|/{Month}(?![0-9]))|{MonthInWords}(?!\p{{L}}))(?:{Of}(?:{LongYear}|{ShortYear}))?(?!\.?[°ºª]|{Unit}|{Of}{Named})
        | (?<![0-9]){Year}(?:{Split}{Named}(?:{Split}{Day}(?![0-9]))?|,?[ ]{{1,3}}{Named}(?<=\p{{L}}{{4}}))
        | (?<!\p{{L}}){Named}(?:[ ]{{1,3}}{Day},?\s{{1,3}}{Year}(?![0-9])|{ToYear}|(?:(?<=\p{{L}}{{4}}|jan|fev|abr|jun|jul|ago|nov)|(?<!{At}dez)(?![ ]{{1,3}}{OtherDate})){SpacedYear})";

    // Not a generated expression, whose code turns the banned-symbol rule off; and no time limit, which would refuse a text by the load of the machine, since the reading is linear.
    private static readonly Regex Written = new(
        $@"(?<![0-9])(?!{MinutesApart})(?:{InThreeNumbers}|{InTwoNumbers})(?![0-9])|(?:{InWords})",
        RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace | RegexOptions.ExplicitCapture | RegexOptions.Compiled,
        Regex.InfiniteMatchTimeout);

    /// <summary>The spans of the dates, in the two readings of a superscript or circled digit: as a digit, and as the note glued to the date.</summary>
    internal static List<IdentifierSpan> Find(string[] text)
    {
        List<int> positions = [.. Enumerable.Range(0, text.Length).Where(at => !IdentifierPoints.IsInvisible(text[at]))];
        char[] digits = [.. positions.Select(at => PlainOf(text[at], notes: false))];
        char[] notes = [.. positions.Select(at => PlainOf(text[at], notes: true))];
        List<IdentifierSpan> found = [];
        // shortcut: at most MostReads rounds, so that no text costs more than its length; a round takes whole chains, and only dates uncovered from the last to the first, or in turns by the two readings, would need more.
        for (var round = 0; round < MostReads; round++)
        {
            List<Range> dates = [.. Taken(digits, notes: false), .. Taken(notes, notes: true)];
            if (dates.Count == 0)
            {
                break;
            }

            foreach (var date in dates)
            {
                digits.AsSpan(date).Fill(Other);
                notes.AsSpan(date).Fill(Other);
                found.Add(new IdentifierSpan(positions[date.Start.Value], positions[date.End.Value - 1] + 1, SanitizationMarker.Date));
            }
        }

        return IdentifierSpan.Joined(found);
    }

    /// <summary>Takes each date out of the plain writing as it is found, since it can uncover the one glued to it: the one after it in this round, the one before it in the next.</summary>
    private static List<Range> Taken(char[] plain, bool notes)
    {
        List<Range> dates = [];
        var at = 0;
        while (Next(plain, at) is { Length: > 0 } date)
        {
            var length = LengthOf(plain.AsSpan(date.Index, date.Length), notes);
            plain.AsSpan(date.Index, length).Fill(Other);
            dates.Add(date.Index..(date.Index + length));
            at = date.Index + length;
        }

        return dates;
    }

    private static ValueMatch Next(char[] plain, int at)
    {
        var dates = Written.EnumerateMatches(plain, at);
        return dates.MoveNext() ? dates.Current : default;
    }

    /// <summary>The length of the date: a digit after the four of the year is a note when the reading took notes for digits.</summary>
    private static int LengthOf(ReadOnlySpan<char> date, bool notes)
    {
        var year = date[(date.LastIndexOf('/') + 1)..];
        var noted = !notes && year.Length > 4 && year[..2] is "18" or "19" or "20" or "21" && !year.ContainsAnyExceptInRange('0', '9');
        return noted ? date.Length - year.Length + 4 : date.Length;
    }

    /// <summary>Whether the text starts with what makes the number before it an hour, a price or a quantity.</summary>
    internal static bool UnitAfter(string[] text) =>
        Regex.IsMatch(string.Concat(text.Where(point => !IdentifierPoints.IsInvisible(point)).Select(point => PlainOf(point, notes: false))), $@"\A{Unit}", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>The letter or digit plainly written, also of a script no date is written in.</summary>
    internal static string LetterOf(string point) => PlainOf(point, notes: false) is var plain and not Other ? plain.ToString() : point;

    /// <summary>The one character that writes the code point plainly, so that the positions of the plain writing map back to the text.</summary>
    internal static char PlainOf(string point, bool notes) => point switch
    {
        _ when IdentifierPoints.IsDigit(point) => notes && !char.IsDigit(point, 0) ? Other : (char)('0' + (int)CharUnicodeInfo.GetNumericValue(point, 0)),
        _ when point[0] is >= '\uFF21' and <= '\uFF5A' && char.IsLetter(point, 0) => char.ToLowerInvariant((char)(point[0] - FullWidth)),
        _ when char.IsLetter(point, 0) => point.Length == 1 ? char.ToLowerInvariant(point[0]) : Other,
        _ when IdentifierPoints.IsDash(point) || Dashes.Contains(point, StringComparison.Ordinal) => '-',
        _ when IdentifierPoints.IsBreak(point) => '\n',
        _ when char.IsWhiteSpace(point, 0) || point == BrailleBlank => ' ',
        _ when Slashes.Contains(point, StringComparison.Ordinal) => '/',
        _ when Bars.Contains(point, StringComparison.Ordinal) => '|',
        _ when Dots.Contains(point, StringComparison.Ordinal) => '.',
        _ when Commas.Contains(point, StringComparison.Ordinal) => ',',
        Colon => ':',
        { Length: 1 } => point[0],
        _ => Other,
    };
}
