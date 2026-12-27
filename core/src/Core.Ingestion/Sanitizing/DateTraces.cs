using System.Text.RegularExpressions;
using Core.Ingestion.Contracts.Residue;

namespace Core.Ingestion.Sanitizing;

/// <summary>Finds what anchors a sanitized text in the calendar: the dates of the step, the forms the step leaves for being something else as often, the holidays and the years.</summary>
internal static class DateTraces
{
    /// <summary>What stands for a character of a date the step finds, so that the day beside it is still read.</summary>
    private const char Taken = '\uE000';

    private const string Day = "(?:3[01]|[12][0-9]|0?[1-9])";
    private const string Month = "(?:1[0-2]|0?[1-9])";
    private const string FullDay = "(?:0[1-9]|[12][0-9]|3[01])";
    private const string FullMonth = "(?:0[1-9]|1[0-2])";
    private const string Year = "(?:1[89]|2[01])[0-9]{2}";
    private const string Ordinal = "(?:[°ºª]|(?:st|nd|rd|th)(?!\\p{L}))?";

    /// <summary>The months in Portuguese, English and Spanish, also misspelled after the first letters.</summary>
    private const string Named = @"(?:(?:jane|janu|ener|fev|feb|mar[cçsz](?![ao]s)|abri|apri|mai(?!s|or)|may|jun[hie]|jul[hiy]|agos|augu|sete[mn]|sept|outu|otu|oct[uo]|nove[mn]|novi|deze[mn]b|dece|dici)\p{L}{0,8}|jan|mar|abr|apr|jun|jul|ago|aug|sep|set|oct|out|nov|dec|dez)(?!\p{L})";

    private const string Roman = @"(?:(?:[ ]?[-./|][ ]?|[ ]{1,3}de[ ]{1,3})(?:x(?:i{1,2})?|ix|iv|v?i{1,3}|v)(?!\p{L}))";

    /// <summary>What joins a day and a month in two digits: a mark or more, a space, or a comma, a semicolon or a colon that writes neither a price nor an hour.</summary>
    private const string Joint = $@"(?:[ ]{{0,3}}[-./|_\\]{{1,3}}\s{{0,3}}|\s{{1,3}}|[ ]{{0,3}};\s{{0,3}}|(?<!\p{{Sc}}[ ]{{0,3}}[0-9]{{2}}),\s{{0,3}}(?!{FullMonth}[ ]?(?:reais|%))|[ ]{{1,3}}:[ ]{{0,3}}|:[ ]{{1,3}}|(?<=2[5-9]|3[01]):)";

    private const string Dates = $@"
        (?<![0-9]|[0-9]:){FullDay}{Joint}{FullMonth}(?:{Joint}[0-9]{{2,4}})?(?![0-9])
        | (?<![0-9])(?:{Day}[ ]{{0,3}}/\s{{0,3}}{Month}|{Month}[ ]?-[ ]?[0-9]{{2}}|{FullDay}{FullMonth}(?:[0-9]{{2}}|{Year})|[0-9]{{2}}{FullMonth}{FullDay})(?![0-9])
        | (?<![0-9]){Day}{Ordinal}(?:[-\s./|_\\,;:]{{0,4}}(?:(?:de|do|del|of)\s{{1,3}})?{Named}|{Roman})
        | (?<!\p{{L}}){Named}[ ]{{1,3}}{Day}{Ordinal}(?![0-9:h])
        | (?<![0-9])(?:{Day}[ ]{{0,3}}(?:,|-|e|a|ou|at[eé]|ao)[ ]{{0,3}}){{1,8}}(?=\[data\]|\uE000)";

    // shortcut: a closed list of holidays and events in Portuguese; add to it when a corpus shows another.
    private const string Holidays = @"(?<!\p{L})(?:natal|r[eé]veillon|ano[- ]novo|carnaval|quarta(?:-feira)?[ ]de[ ]cinzas|semana[ ]santa|sexta(?:-feira)?[ ]santa|p[aá]scoa|tiradentes|corpus[ ]christi|finados
        |dia[ ]d(?:e|o|a|os|as)[ ](?:trabalho|trabalhador|m[aã]es?|pais?|crian[cç]as?|namorados|mulher|independ[eê]ncia|reis|bandeira|professor|professores)|consci[eê]ncia[ ]negra
        |proclama[cç][aã]o[ ]da[ ]rep[uú]blica|nossa[ ]senhora[ ]aparecida|s[aã]o[ ]jo[aã]o|festas?[ ]juninas?|elei[cç](?:[aã]o|[oõ]es)|copa[ ]do[ ]mundo|black[ ]friday|halloween|christmas)(?!\p{L})";

    private const string Years = $@"(?<![0-9]|[0-9][.,]){Year}(?![0-9]|[.,][0-9])|(?<!\p{{L}}){WrittenDates.YearInWords}|(?<=['’]|(?<!\p{{L}})anos?[ ](?:de[ ])?)[0-9]{{2}}(?![0-9])";

    // Not a generated expression and no time limit, for the reasons WrittenDates gives.
    private static readonly Regex Traces = new(
        $"(?<{ResidueKind.Date}>{Dates})|(?<{ResidueKind.Holiday}>{Holidays})|(?<{ResidueKind.Year}>{Years})",
        RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace | RegexOptions.ExplicitCapture | RegexOptions.Compiled,
        Regex.InfiniteMatchTimeout);

    internal static IEnumerable<ResidueSpan> Find(string[] text)
    {
        List<int> positions = [.. Enumerable.Range(0, text.Length).Where(at => !IdentifierPoints.IsInvisible(text[at]))];
        var dates = WrittenDates.Find(text);
        var taken = dates.SelectMany(date => Enumerable.Range(date.Start, date.End - date.Start)).ToHashSet();
        var plain = new string([.. positions.Select(at => taken.Contains(at) ? Taken : WrittenDates.PlainOf(text[at], notes: false))]);
        return dates.Select(date => new ResidueSpan(date.Start, date.End, ResidueKind.Date))
            .Concat(Traces.Matches(plain).Select(match => new ResidueSpan(positions[match.Index], positions[match.Index + match.Length - 1] + 1, KindOf(match))));
    }

    private static ResidueKind KindOf(Match match) => new[] { ResidueKind.Date, ResidueKind.Holiday, ResidueKind.Year }.First(kind => match.Groups[kind.ToString()].Success);
}
