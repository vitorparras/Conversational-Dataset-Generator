using System.Collections;
using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Export.Auditing;
using Core.Ingestion.Contracts.Residue;
using Core.Ingestion.Sanitizing;
using static Core.Export.Tests.Auditing.Auditing;

namespace Core.Export.Tests.Auditing;

/// <summary>The audit reads a text in linear work, whatever the names it looks for: the code points and the words it asks for are counted, and no clock is read.</summary>
public sealed class ResidueAuditCostTests
{
    private const int Eightfold = 8;

    /// <summary>The ceiling of the growth of a text eight times as long: 8 when linear, the ends of the text aside, and 64 when quadratic.</summary>
    private const int LinearGrowth = 10;

    [Theory]
    [InlineData("zqxana ", 500)]
    [InlineData("z q x a n a ", 200)]
    [InlineData("000.000.000-01 , ", 100)]
    [InlineData("a@b.invalid ", 100)]
    [InlineData("3, ", 500)]
    [InlineData("zqxana [contato] ", 25)]
    [InlineData("[contato] ", 50)]
    [InlineData("\u200B", 1_000)]
    [InlineData("zqxana", 500)]
    public void LongTextIsReadInLinearTime(string unit, int length)
    {
        var (shortWork, longWork) = (Work(unit, length), Work(unit, Eightfold * length));

        Assert.InRange(shortWork, length, long.MaxValue);
        Assert.InRange(longWork, shortWork, LinearGrowth * shortWork);
    }

    /// <summary>A name costs in line with its words, although each of its runs of words is kept.</summary>
    [Fact]
    public void LongNameIsReadInLinearTime()
    {
        const int Words = 50;
        var (shortWork, longWork) = (Read(Words), Read(Eightfold * Words));

        Assert.InRange(shortWork, Words, long.MaxValue);
        Assert.InRange(longWork, shortWork, LinearGrowth * shortWork);

        static long Read(int words) =>
            Asked(Named with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [string.Join(' ', Enumerable.Repeat("Zqxana", words))] } });
    }

    /// <summary>A thousand names more cost no reading more.</summary>
    [Fact]
    public void MoreNamesCostNoMoreReading() => Assert.Equal(Work("zqxana ", 500, names: 1), Work("zqxana ", 500, names: 1_000));

    /// <summary>The messages of a conversation share its names, which are read no more for a thousand messages than for one.</summary>
    [Fact]
    public void MoreMessagesOfAConversationCostNoMoreReadingOfItsNames()
    {
        var one = NamesRead(1);

        Assert.InRange(one, 1, long.MaxValue);
        Assert.Equal(one, NamesRead(1_000));

        static long NamesRead(int messages)
        {
            IReadOnlyCollection<string> names = [Name, "Vruxo"];
            return Asked(Named with { Names = Enumerable.Range(0, messages).ToDictionary(at => $"ZQX{at}", _ => names) });
        }
    }

    /// <summary>How many code points and words are asked for to audit the unit repeated as many times as the length; what reading the names costs is left out.</summary>
    private static long Work(string unit, int length, int names = 1_000)
    {
        var knowledge = Named with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [Name, .. Enumerable.Range(1_000, names).Select(at => $"Zqxana Qz{at}")] } };
        return Asked(knowledge, Items(string.Concat(Enumerable.Repeat(unit, length)))) - Asked(knowledge);
    }

    private static long Asked(AuditKnowledge knowledge, params AuditedFile[] files)
    {
        var tally = new Tally();
        _ = new ResidueAudit(new CountedForms(new ResidueForms(new CountedBoundaries(tally)), tally), new TextBoundaries()).Find(files, knowledge);
        return tally.Asked;
    }

    private sealed class Tally
    {
        internal long Asked { get; set; }
    }

    /// <summary>A list that counts each element asked for, by its place or in order.</summary>
    private sealed class Counted<T>(IReadOnlyList<T> items, Tally tally) : IReadOnlyList<T>
    {
        public int Count => items.Count;

        public T this[int index]
        {
            get
            {
                tally.Asked++;
                return items[index];
            }
        }

        public IEnumerator<T> GetEnumerator() => Enumerable.Range(0, Count).Select(at => this[at]).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class CountedForms(IResidueForms forms, Tally tally) : IResidueForms
    {
        public IReadOnlyList<ResidueSpan> Find(string text) => forms.Find(text);

        public IReadOnlyList<ResidueWord> Words(string text) => new Counted<ResidueWord>(forms.Words(text), tally);
    }

    private sealed class CountedBoundaries(Tally tally) : ITextBoundaries
    {
        private readonly TextBoundaries boundaries = new();

        public bool SplitsPair(string text, int utf16Index) => boundaries.SplitsPair(text, utf16Index);

        public string Slice(string text, Occurrence occurrence) => boundaries.Slice(text, occurrence);

        public string Span(string text, int start, int until) => boundaries.Span(text, start, until);

        public int CodePointCount(string text) => boundaries.CodePointCount(text);

        public IReadOnlyList<string> CodePoints(string text) => new Counted<string>(boundaries.CodePoints(text), tally);
    }
}
