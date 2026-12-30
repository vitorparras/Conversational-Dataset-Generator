using System.Text.RegularExpressions;
using Core.Boundary.Contracts;
using Core.Ingestion.Contracts.Sanitizing;
using Core.Ingestion.Deciding;
using Core.Ingestion.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>The synthetic set that leaves with an export, against the steps the core runs.</summary>
public sealed class SanitizationCasesTests
{
    private const string Document = @"\d{3}\.\d{3}\.\d{3}-\d{2}";

    private static readonly string[] Steps = [.. StepConformance.Registered().Select(step => step.Name)];

    [Fact]
    public void EveryStepHasACase()
    {
        Assert.Empty(SanitizationCases.StepsWithoutACase(Steps));
        Assert.All(SanitizationCases.All, one => Assert.Contains(one.Step, Steps));
    }

    [Fact]
    public void EveryMarkerHasACase()
    {
        var cases = SanitizationCases.All;

        Assert.All(
            Enum.GetValues<SanitizationMarker>().Select(SanitizationMarkers.Text),
            marker => Assert.Contains(cases, one => one.Sanitized.Contains(marker, StringComparison.Ordinal) && !one.Raw.Contains(marker, StringComparison.Ordinal)));
    }

    /// <summary>The list is read only while the test runs, never to list the tests, and a failure tells the place and the case.</summary>
    [Fact]
    public void EveryCaseGivesItsOutput() =>
        Assert.All(SanitizationCases.All, one =>
        {
            var sanitized = Sanitizing.Sanitized(Sanitizing.Sanitizer([.. StepConformance.Registered()]), one.Raw, DecidedOf(one));

            Assert.Equal(one.Sanitized, sanitized.Text);
            Assert.Equal(one.Step, Assert.Single(sanitized.Report, step => step.Edits.Count > 0).Name);
        });

    [Theory]
    [InlineData("invalid2.")]
    [InlineData("invalid.2")]
    [InlineData("invalid...pode")]
    [InlineData("\uFF0Einvalid.")]
    [InlineData("\uFF20exemplo")]
    [InlineData("8h30 - ")]
    public void EveryRuleOfTheAddressAndOfTheHourHasACase(string written) =>
        Assert.Contains(SanitizationCases.All, one => one.Raw.Contains(written, StringComparison.Ordinal));

    /// <summary>The rule of the export refuses with what this gives, which its own tests hold.</summary>
    [Fact]
    public void StepWithoutACaseStopsTheExport() =>
        Assert.Equal(["zqx_nova", "zqx_outra"], SanitizationCases.StepsWithoutACase([Steps[0], "zqx_nova", .. Steps[1..], "zqx_outra"]));

    /// <summary>Nothing of the set is of anyone: a document has the wrong check digits, a telephone the area code 00 and an address the reserved domain, also with a digit after it, while the name of a person is seen only by reading the cases.</summary>
    [Fact]
    public void NoCaseHoldsAnythingThatCouldBeOfSomeone()
    {
        Assert.All(SanitizationCases.All, one =>
        {
            Assert.Equal(one.Step == "identificadores" ? 1 : 0, InvalidIn(one.Raw).Count);
            Assert.Empty(OfSomeoneIn(one.Raw));
        });
        var documents = SanitizationCases.All.SelectMany(one => Found(one.Raw, Document)).Select(found => found.Value.Where(char.IsAsciiDigit).Select(digit => digit - '0').ToArray());
        Assert.DoesNotContain(documents, digits => CheckOf(digits[..9]) == digits[9] && CheckOf(digits[..10]) == digits[10]);
    }

    /// <summary>A telephone of an area code that exists is told even beside a value that is not valid; the numbers here start with a zero, which no telephone does.</summary>
    [Theory]
    [InlineData("(11) 0000-0000")]
    [InlineData("11 0000 0000")]
    [InlineData("0000-0000")]
    public void FixedTelephoneIsToldBesideAnInvalidValue(string telephone) =>
        Assert.NotEmpty(OfSomeoneIn($"O telefone era (00) 90000-0000 e agora é {telephone}."));

    private static List<string> InvalidIn(string text) =>
        [.. Found(text, $@"{Document}|\(00\) \d{{5}}-\d{{4}}|\w+[@\uFF20]exemplo[.\uFF0E]invalid2?\b").Select(found => found.Value)];

    /// <summary>What has the look of an address, of a telephone or of a document once the values that are not valid are taken away.</summary>
    private static MatchCollection OfSomeoneIn(string text) =>
        Found(InvalidIn(text).Aggregate(text, (left, value) => left.Replace(value, "", StringComparison.Ordinal)), @"@|\d{5}|\d{4}\W{0,3}\d{4}|\d[\d./-]{9,}\d");

    private static MatchCollection Found(string text, string pattern) => Regex.Matches(text, pattern, RegexOptions.None, TimeSpan.FromSeconds(1));

    private static int CheckOf(int[] body) => body.Select((digit, at) => digit * (body.Length + 1 - at)).Sum() * 10 % 11 % 10;

    private static DecidedOccurrence[] DecidedOf(SanitizationCase one) =>
    [
        .. one.Occurrences.Select(found => new Occurrence(found.Start, found.End, found.Kind, found.PartOfSpeech, found.SyntacticRole))
            .Select(occurrence => new DecidedOccurrence(occurrence, DestinationPolicy.Of(occurrence))),
    ];
}
