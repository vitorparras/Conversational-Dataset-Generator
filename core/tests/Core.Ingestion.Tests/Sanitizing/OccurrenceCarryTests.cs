using Core.Ingestion.Deciding;
using Core.Ingestion.Sanitizing;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>
/// What becomes of an occurrence a step rewrites or removes in part (contracts of phase 004): it goes on to its destination over what the step wrote, or leaves whole with what the
/// step removed, under the marker of the step. The names are synthetic.
/// </summary>
public sealed class OccurrenceCarryTests
{
    private const string MisreadName = "ZqxbrÃ£o chegou";

    private const string RepairedName = "Zqxbrão";

    private const string Header = "Relatório ZQX-7 — cópia";

    /// <summary>A text where each step but the destinations, whose edits are the occurrences themselves, has an edit, with four code points after the end of its first.</summary>
    private static readonly Dictionary<string, string> Samples = new(StringComparer.Ordinal)
    {
        ["codificacao"] = "ZqxbrÃ£ Qzk fim",
        ["artefatos"] = Header + "\nQzk um.\f" + Header + "\nLinha dois.\f" + Header + "\nLinha três.",
        ["identificadores"] = "CPF 100.200.300-00 Qzk fim",
        ["datas"] = "12/03/2024 Qzk fim",
    };

    [Fact]
    public void NameTheRepairRewritesIsPseudonymizedAsRepaired()
    {
        var clean = Sanitized(Sanitizer(new EncodingRepairStep(Boundaries), new DestinationsStep()), MisreadName, Pseudonymized(0, 8));

        var pseudonym = Assert.Single(clean.Pseudonyms);
        Assert.Equal(RepairedName, Cut(clean.Text, pseudonym.Occurrence.Start, pseudonym.Occurrence.End));
    }

    [Fact]
    public void NameTheRepairRewritesIsPseudonymizedAsRepairedInTheRerun()
    {
        var rerun = new SanitizationRerun(Sanitizer(new EncodingRepairStep(Boundaries), new DestinationsStep()));

        var again = rerun.Rerun(MisreadName, [Pseudonymized(0, 8)], held: null);

        var clean = Assert.IsType<SanitizedText>(again.Result.Sanitized);
        var pseudonym = Assert.Single(clean.Pseudonyms);
        Assert.Equal(RepairedName, Cut(clean.Text, pseudonym.Occurrence.Start, pseudonym.Occurrence.End));
    }

    [Fact]
    public void RemovedTheRepairRewritesLeavesUnderItsMarker()
    {
        var clean = Sanitized(Sanitizer(new EncodingRepairStep(Boundaries), new DestinationsStep()), "zqxtokÃ£ fim", Data(0, 8));

        Assert.Equal("[dado] fim", clean.Text);
    }

    [Fact]
    public void RemovedAStepRemovesInPartLeavesWholeUnderTheMarkerOfTheStep()
    {
        var cutting = new FixedStep("zqx_parte", _ => [new SanitizationEdit(0, 3, SanitizationMarker.Document)]);

        var clean = Sanitized(Sanitizer(cutting, new DestinationsStep()), "zqxtokzqx fim", Data(0, 9));

        Assert.Equal("[documento] fim", clean.Text);
    }

    // Whatever its destination: a preserved occurrence a step removes in part leaves whole too.
    [Fact]
    public void PreservedAStepRemovesInPartLeavesWholeUnderTheMarkerOfTheStep()
    {
        var cutting = new FixedStep("zqx_parte", _ => [new SanitizationEdit(0, 3, SanitizationMarker.Data)]);

        var clean = Sanitized(Sanitizer(cutting, new DestinationsStep()), "Zqxlandia fim", Preserved(0, 9));

        Assert.Equal("[dado] fim", clean.Text);
    }

    [Fact]
    public void NameAStepRewritesInPartIsPseudonymizedOverWhatTheStepWrote()
    {
        var rewriting = new FixedStep("zqx_letras", _ => [SanitizationEdit.Rewriting(3, 5, "q", Boundaries)]);

        var clean = Sanitized(Sanitizer(rewriting, new DestinationsStep()), "Zqxbrio chegou", Pseudonymized(0, 7));

        var pseudonym = Assert.Single(clean.Pseudonyms);
        Assert.Equal("Zqxqio", Cut(clean.Text, pseudonym.Occurrence.Start, pseudonym.Occurrence.End));
    }

    // Both go on over the letter the rewrite wrote, so their spans overlap and the swap joins them under the first (PseudonymSwapTests).
    [Fact]
    public void TwoNamesOneRewriteTouchesBothGoOnOverWhatItWrote()
    {
        var rewriting = new FixedStep("zqx_letras", _ => [SanitizationEdit.Rewriting(3, 8, "q", Boundaries)]);

        var clean = Sanitized(Sanitizer(rewriting, new DestinationsStep()), "Zqxbr Qzkio chegou", Pseudonymized(0, 5), Pseudonymized(6, 11));

        Assert.Equal([(0, 4), (3, 7)], clean.Pseudonyms.Select(pseudonym => (pseudonym.Occurrence.Start, pseudonym.Occurrence.End)));
        Assert.Equal([(0, 5), (6, 11)], clean.Sources.Select(source => (source.Start, source.End)));
    }

    [Fact]
    public void NameThatTakesNoCodePointAtTheStartOfARewriteStaysWhereItLies()
    {
        var rewriting = new FixedStep("zqx_letras", _ => [SanitizationEdit.Rewriting(3, 5, "q", Boundaries)]);

        var clean = Sanitized(Sanitizer(rewriting, new DestinationsStep()), "Zqxbrio chegou", Pseudonymized(3, 3));

        var pseudonym = Assert.Single(clean.Pseudonyms);
        Assert.Equal((3, 3), (pseudonym.Occurrence.Start, pseudonym.Occurrence.End));
    }

    [Fact]
    public void RemovedAcrossTheEdgeOfARepeatedLineLeavesUnderItsMarker()
    {
        const string raw = Header + "\nzqxtok fim.\f" + Header + "\nLinha dois.\f" + Header + "\nLinha três.";

        var clean = Sanitized(Sanitizer(new FormatArtifactStep(Boundaries), new DestinationsStep()), raw, Data(18, 30));

        Assert.Equal("[dado] fim.\fLinha dois.\fLinha três.", clean.Text);
    }

    [Fact]
    public void StepsWithASampleAreEveryStepButTheDestinations()
    {
        var steps = StepConformance.Registered().Select(step => step.Name).Where(name => name != "destinos").Order(StringComparer.Ordinal);

        Assert.Equal(steps, Samples.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("codificacao")]
    [InlineData("artefatos")]
    [InlineData("identificadores")]
    [InlineData("datas")]
    public void RemovedAStepCutsLeavesNoPartOfItInTheText(string name)
    {
        var (clean, tail) = Cutting(name, Data);

        Assert.DoesNotContain(tail, clean.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("codificacao")]
    [InlineData("artefatos")]
    [InlineData("identificadores")]
    [InlineData("datas")]
    public void NameAStepCutsIsPseudonymizedOrLeavesWhole(string name)
    {
        var (clean, tail) = Cutting(name, Pseudonymized);

        var covered = clean.Pseudonyms.Any(pseudonym => Cut(clean.Text, pseudonym.Occurrence.Start, pseudonym.Occurrence.End).Contains(tail, StringComparison.Ordinal));
        Assert.True(covered || !clean.Text.Contains(tail, StringComparison.Ordinal));
    }

    [Fact]
    public void PseudonymKeepsTheSpanOfTheRawTextItCameFrom()
    {
        var clean = Sanitized(Sanitizer(new EncodingRepairStep(Boundaries), new DestinationsStep()), "zqx: " + MisreadName, Pseudonymized(5, 13));

        var source = Assert.Single(clean.Sources);
        Assert.Equal((5, 13, "Zqxbrão"), (source.Start, source.End, Cut(clean.Text, clean.Pseudonyms[0].Occurrence.Start, clean.Pseudonyms[0].Occurrence.End)));
    }

    /// <summary>The sample of the step sanitized by it and the destinations, with an occurrence from the last code point of its first edit to four past it, and those four.</summary>
    private static (SanitizedText Clean, string Tail) Cutting(string name, Func<int, int, DecidedOccurrence> occurrence)
    {
        var raw = Samples[name];
        var step = StepConformance.Registered().Single(registered => registered.Name == name);
        var end = step.Edits(new StepInput(raw, []))[0].End;
        return (Sanitized(Sanitizer(step, new DestinationsStep()), raw, occurrence(end - 1, end + 4)), Cut(raw, end, end + 4));
    }
}
