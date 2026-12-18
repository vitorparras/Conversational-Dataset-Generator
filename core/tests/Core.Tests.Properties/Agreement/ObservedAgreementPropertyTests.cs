using System.Numerics;
using Core.Agreement;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Agreement;

/// <summary>What holds for the observed agreement of any readings (docs/requisitos/016-metricas-recalculaveis.md).</summary>
public sealed class ObservedAgreementPropertyTests
{
    private static readonly string[] People = ["P1", "P2", "P3"];
    private static readonly string[] Codes = ["a", "b", "c", "d"];

    // Up to eight items read by some of three people, undecided now and then, tied or chosen, with the later items repeating the message of the first ones.
    private static readonly Gen<ItemReading[]> Campaigns =
        from items in Gen.Int[1, 8]
        from rows in Gen.Select(Gen.Int[0, 5], Gen.Int[0, 15], Gen.Int[0, 3], Gen.Bool).Array[items * People.Length]
        select rows.SelectMany((row, index) => Row(index, row.Item1, row.Item2, row.Item3, row.Item4)).ToArray();

    private static readonly Gen<(ItemReading[] Rows, ItemReading[] Shuffled)> Orders =
        from rows in Campaigns from shuffled in Gen.Shuffle(rows) select (rows, shuffled);

    [Theory]
    [InlineData(ReplicatedCounting.Once)]
    [InlineData(ReplicatedCounting.Every)]
    [Trait("Kind", "Property")]
    public void OrderOfTheRowsChangesNothing(ReplicatedCounting counting) =>
        PropertyRunner.FromProcess().Check(
            Orders, order => Assert.Equal(ObservedAgreementMeasure.Of(order.Rows, counting), ObservedAgreementMeasure.Of(order.Shuffled, counting)));

    [Theory]
    [InlineData(ReplicatedCounting.Once)]
    [InlineData(ReplicatedCounting.Every)]
    [Trait("Kind", "Property")]
    public void AgreementStaysBetweenZeroAndOne(ReplicatedCounting counting) =>
        PropertyRunner.FromProcess().Check(Campaigns, rows =>
        {
            var measured = ObservedAgreementMeasure.Of(rows, counting);

            Assert.All(
                new[] { measured.Total, measured.Partial, measured.Principal.Observed }.Select(observed => observed.Value).OfType<Fraction>(),
                value => Assert.InRange(value.Numerator, BigInteger.Zero, value.Denominator));
        });

    private static IEnumerable<ItemReading> Row(int index, int presence, int marks, int principal, bool derived)
    {
        if (presence == 0)
        {
            return [];
        }

        var item = (index / People.Length) + 1;
        var categories = Codes.Where((_, code) => (marks & (1 << code)) != 0).ToList();
        return [new ItemReading(item, People[index % People.Length], categories, categories.Count == 0 ? null : categories[principal % categories.Count], derived, item > 5 ? item - 5 : null)];
    }
}
