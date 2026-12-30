using Core.Ingestion.Deciding;
using Core.Ingestion.Sanitizing;
using Core.Tests.Support.Harness;
using CsCheck;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>The same material and the same version of the steps give the same sanitized text, in this process or any other (issue 87, CA-4).</summary>
public sealed class SanitizationDeterminismTests
{
    private const string DestinationsOnly = "8fe75d152cd839a63e9e5bbc48e600a557235f8b96a05d4543047b7ec4aa52e2";

    private static readonly Gen<string> Pieces = Gen.OneOf("Qz", "\u00E9", "e\u0301", "\U0001F600", "\U0001F468\u200D\U0001F469", " ", "7");

    private static readonly Gen<(string Raw, DecidedOccurrence[] Decided)> Materials = Gen.Int[1, 10].SelectMany(count => Pieces.Array[count]).SelectMany(pieces =>
    {
        var raw = string.Concat(pieces);
        var length = raw.EnumerateRunes().Count();
        var occurrence = Gen.Int[0, length].SelectMany(start => Gen.Int[start, length].SelectMany(end => Gen.Int[0, 2].Select(kind => Of(kind, start, end))));
        return occurrence.Array[0, 4].Select(decided => (raw, decided));
    });

    [Fact]
    [Trait("Kind", "Property")]
    public void SameMaterialAndVersionGiveTheSameTextInAnyProcess() =>
        PropertyRunner.FromProcess().Check(Materials, generated =>
        {
            var (raw, decided) = generated;

            var here = Sanitized(OfDestinations(), raw, decided);
            var there = Sanitized(OfDestinations(), raw, decided);

            Assert.Equal((here.Version, here.Text), (there.Version, there.Text));
        });

    [Fact]
    public void KnownMaterialGivesTheSameWrittenTextInEveryProcessThatRunsIt()
    {
        const string raw = "token Kq7Zx9 do Wvkt é \U0001F600 fim";

        var sanitized = Sanitized(OfDestinations(), raw, Data(6, 12), Data(10, 15), Pseudonymized(16, 20), Preserved(21, 23), Data(24, 25));

        Assert.Equal((DestinationsOnly, "token [dado] Wvkt é [dado] fim"), (sanitized.Version, sanitized.Text));
    }

    [Fact]
    public void TheVersionIsDerivedFromTheDeclaredStepsAloneAndNotFromTheProcess() =>
        Assert.Equal(DestinationsOnly, new SanitizationSteps([new DestinationsStep()]).Version);

    /// <summary>The digest of "primeiro@1", a line break and "destinos@2": each step stands on its own line.</summary>
    [Fact]
    public void TheVersionOfTwoStepsReadsEachOnItsOwnLine() =>
        Assert.Equal(
            "03c53638ae87bc043b2f8787f62031a3cdc1297feafdd9495489fd1bdc0a3640",
            new SanitizationSteps([FixedStep.Nothing("primeiro"), new DestinationsStep()]).Version);

    private static DecidedOccurrence Of(int kind, int start, int end) => kind switch
    {
        0 => Data(start, end),
        1 => Pseudonymized(start, end),
        _ => Preserved(start, end),
    };
}
