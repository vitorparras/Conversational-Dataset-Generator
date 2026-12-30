using System.Text.Json;
using Core.Boundary.Text;
using Core.Export.Auditing;
using Core.Ingestion.Contracts.Residue;
using Core.Ingestion.Sanitizing;
using static Core.Export.Tests.Auditing.Auditing;
using Files = System.IO.File;

namespace Core.Export.Tests.Auditing;

/// <summary>What is left of a name of the map beside the marker of a contact, whose address took the rest of it (#1651).</summary>
public sealed class NamePartTests
{
    /// <summary>The name without its last word, in any case, whatever the sign that glued the rest to the address, and whether it was written whole or from its second word on.</summary>
    [Theory]
    [InlineData("Zqx Zqw&zqk@exemplo.invalid", "Zqx Zqw", 3)]
    [InlineData("Zqx Zqw'zqk@exemplo.invalid", "Zqx Zqw", 3)]
    [InlineData("Zqx Zqw-zqk@exemplo.invalid", "Zqx Zqw", 3)]
    [InlineData("Zqx Zqw.zqk@exemplo.invalid", "Zqx Zqw", 3)]
    [InlineData("Zqx Zqw_zqk@exemplo.invalid", "Zqx Zqw", 3)]
    [InlineData("Zqx Zqw+zqk@exemplo.invalid", "Zqx Zqw", 3)]
    [InlineData("Zqx Zqw%zqk@exemplo.invalid", "Zqx Zqw", 3)]
    [InlineData("zqx zqw-zqk@exemplo.invalid", "Zqx Zqw", 3)]
    [InlineData("ZQX ZQW-zqk@exemplo.invalid", "Zqx Zqw", 3)]
    [InlineData("Zqx de Zqw&zqk@exemplo.invalid", "Zqx de Zqw", 6)]
    [InlineData("zqx de zqw&zqk@exemplo.invalid", "Zqx de Zqw", 6)]
    [InlineData("Zqx Zqw Zqy&zqk@exemplo.invalid", "Zqx Zqw Zqy", 7)]
    [InlineData("Zqx Zqw-Zqy&zqk@exemplo.invalid", "Zqx Zqw Zqy", 3)]
    [InlineData("Zqw Zqy&zqk@exemplo.invalid", "Zqx Zqw Zqy", 3)]
    [InlineData("zqw zqy-zqk@exemplo.invalid", "Zqx Zqw Zqy", 3)]
    [InlineData("Zqw Zqy Zqv&zqk@exemplo.invalid", "Zqx Zqw Zqy Zqv", 7)]
    [InlineData("Zqw de Zqy&zqk@exemplo.invalid", "Zqx Zqw de Zqy", 6)]
    [InlineData("ZqxZqw Zqy&zqk@exemplo.invalid", "Zqx Zqw Zqy", 6)]
    [InlineData("zqxde zqw&zqk@exemplo.invalid", "Zqx de Zqw", 5)]
    [InlineData("Zqx ZqwZqy Zqv&zqk@exemplo.invalid", "Zqx Zqw Zqy Zqv", 10)]
    public void NameWithoutItsLastWordBeforeAContactBlocks(string raw, string name, int end)
    {
        var left = Cleaned(raw);

        Assert.EndsWith(" [contato]", left, StringComparison.Ordinal);
        Assert.Equal([(0, end)], Blocking(left, name));
    }

    /// <summary>The name without its first word, in any case, after the domain that took it, and whether it was written whole or without its last word.</summary>
    [Theory]
    [InlineData("zqk@exemplo.invalid.Zqx-Zqw", "[contato]-Zqw", "Zqx Zqw", 10, 13)]
    [InlineData("zqk@exemplo.invalid.zqx-zqw", "[contato]-zqw", "Zqx Zqw", 10, 13)]
    [InlineData("zqk@exemplo.invalid_zqk.Zqx Zqw", "[contato] Zqw", "Zqx Zqw", 10, 13)]
    [InlineData("zqk@exemplo.invalid.Zqx\u2014Zqw", "[contato]\u2014Zqw", "Zqx Zqw", 10, 13)]
    [InlineData("zqk@exemplo.invalid\u2014zqk.Zqx Zqw", "[contato] Zqw", "Zqx Zqw", 10, 13)]
    [InlineData("zqk@exemplo.invalid\u00B7zqk.Zqx Zqw", "[contato] Zqw", "Zqx Zqw", 10, 13)]
    [InlineData("zqk@exemplo.invalid.Zqx de Zqw", "[contato] de Zqw", "Zqx de Zqw", 10, 16)]
    [InlineData("zqk@exemplo.invalid.ZQX ZQW ZQY", "[contato] ZQW ZQY", "Zqx Zqw Zqy", 10, 17)]
    [InlineData("zqk@exemplo.invalid.Zqx-Zqw", "[contato]-Zqw", "Zqx Zqw Zqy", 10, 13)]
    [InlineData("zqk@exemplo.invalid_zqk.zqx zqw", "[contato] zqw", "Zqx Zqw Zqy", 10, 13)]
    [InlineData("zqk@exemplo.invalid.Zqx Zqw Zqy", "[contato] Zqw Zqy", "Zqx Zqw Zqy Zqv", 10, 17)]
    [InlineData("zqk@exemplo.invalid.Zqx Zqw", "[contato] Zqw", "Zqx Zqw de Zqy", 10, 13)]
    [InlineData("zqk@exemplo.invalid.Zqx ZqwZqy", "[contato] ZqwZqy", "Zqx Zqw Zqy", 10, 16)]
    [InlineData("zqk@exemplo.invalid.Zqx Zqw Zqy&zqk@exemplo.invalid", "[contato] Zqw [contato]", "Zqx Zqw Zqy", 10, 13)]
    public void NameWithoutItsFirstWordAfterAContactBlocks(string raw, string left, string name, int start, int end)
    {
        Assert.Equal(left, Cleaned(raw));
        Assert.Equal([(start, end)], Blocking(left, name));
    }

    /// <summary>The name an address outside ASCII is glued to whole is found whole, as before.</summary>
    [Fact]
    public void NameAfterADomainThatTookNoneOfItIsFoundWhole() => Assert.Equal([(10, 17)], Blocking(Cleaned("zqk@exemplo.invalid\u2014Zqx Zqw"), "Zqx Zqw"));

    [Theory]
    [InlineData("[contato] Zqx")]
    [InlineData("Zqw [contato]")]
    [InlineData("Zqx oi [contato]")]
    [InlineData("[contato] oi Zqw")]
    [InlineData("Zqx 7 [contato]")]
    [InlineData("Zqx [data] [contato]")]
    [InlineData("[contato] [data] Zqw")]
    [InlineData("Zqx PESSOA_12345678 [contato]")]
    [InlineData("Zqx [data]")]
    [InlineData("Zqx [documento]")]
    [InlineData("Zqx [dado]")]
    [InlineData("Zqx")]
    [InlineData("Zqx contato")]
    [InlineData("Zq [contato]")]
    [InlineData("Zqxa [contato]")]
    [InlineData("z q x [contato]")]
    [InlineData("zq x [contato]")]
    [InlineData("[contato] z q w")]
    [InlineData("[contato] zq w")]
    [InlineData("Z. [contato]")]
    public void WhatTheCleaningDoesNotLeaveOfANameIsNotFound(string text) => Assert.Empty(Found(text, Of("Zqx Zqw")));

    /// <summary>The last word before the contact and the first after it, which the address would have taken, and words that are not next to each other in the name.</summary>
    [Theory]
    [InlineData("Zqx Zqw Zqy", "Zqy [contato]")]
    [InlineData("Zqx Zqw Zqy", "Zqx Zqy [contato]")]
    [InlineData("Zqx Zqw Zqy", "[contato] Zqx")]
    [InlineData("Zqx Zqw Zqy", "[contato] Zqx Zqw")]
    [InlineData("Zqx Zqw Zqy", "ZqwZqy [contato]")]
    [InlineData("Zqx Zqw Zqy", "[contato] ZqxZqw")]
    [InlineData("Zqx Zqw Zqy", "Zqxde [contato]")]
    [InlineData("Zqx Zqw Zqy", "Zqw oi [contato]")]
    [InlineData("Zqx Zqw Zqy", "[contato] oi Zqw")]
    [InlineData("Zqx de Zqw", "de [contato]")]
    [InlineData("Zqx de Zqw", "[contato] de")]
    public void WhatTheAddressWouldHaveTakenIsNotFound(string name, string text) => Assert.Empty(Found(text, Of(name)));

    [Theory]
    [InlineData("Zqx[contato]")]
    [InlineData("Zqx: [contato]")]
    [InlineData("Zqx\n([contato]")]
    [InlineData("Zqx \U0001F602 [contato]")]
    [InlineData("Zqx\u200B [contato]")]
    public void AnySpaceOrSignMayStandBetween(string text) => Assert.Equal([(0, 3)], Blocking(text, "Zqx Zqw"));

    /// <summary>A particle, a letter or a number that a name of the map starts or ends with stands beside a contact in any text.</summary>
    [Theory]
    [InlineData("de Zqw", "de [contato]")]
    [InlineData("da Zqw", "da [contato]")]
    [InlineData("do Zqw", "do [contato]")]
    [InlineData("das Zqw", "das [contato]")]
    [InlineData("dos Zqw", "Dos [contato]")]
    [InlineData("E Zqw", "e [contato]")]
    [InlineData("Z Zqw", "z [contato]")]
    [InlineData("Zqx 77", "[contato] 77")]
    [InlineData("Zqx7", "zqx [contato]")]
    [InlineData("Zqx", "zq [contato]")]
    public void WhatIsNoWordOfTheNameIsNotFound(string name, string text) => Assert.Empty(Found(text, Of(name)));

    [Theory]
    [InlineData("Zqx Zqx", "Zqx [contato]", 0, 3)]
    [InlineData("Zqx Zqx", "[contato] Zqx", 10, 13)]
    [InlineData("Zqx de Zqw", "Zqx de [contato]", 0, 6)]
    [InlineData("Zqx de Zqw", "[contato] de Zqw", 10, 16)]
    [InlineData("Zqx Zqw Zqy", "Zqw [contato]", 0, 3)]
    [InlineData("Zqx Zqw Zqy Zqv", "Zq x Zqw [contato]", 5, 8)]
    [InlineData("Zqx Zqw Zqy Zqv", "[contato] Zqw Zq y", 10, 13)]
    [InlineData("Zqx Zqw Zqy", "[contato] Zqw", 10, 13)]
    [InlineData("Zqx Zqw Zqy", "[contato] Zqw [contato]", 10, 13)]
    public void RepeatedWordParticleAtTheEdgeAndMiddleWordBlock(string name, string text, int start, int end) => Assert.Equal([(start, end)], Blocking(text, name));

    [Fact]
    public void PartIsOfOneNameOnly() => Assert.Equal([(4, 11)], Blocking("Zqa Zqb Zqc [contato]", "Zqa Zqb Zqv", "Zqb Zqc Zqd Zqe"));

    /// <summary>A name longer than the parts that are looked for still blocks on either side, by the words nearest to the contact.</summary>
    [Theory]
    [InlineData("Zqa Zqb Zqc Zqd Zqe Zqf Zqg Zqh Zqi [contato]", 4, 35)]
    [InlineData("[contato] Zqb Zqc Zqd Zqe Zqf Zqg Zqh Zqi Zqj", 10, 41)]
    public void LongNameBlocksByTheWordsNearestToTheContact(string text, int start, int end) => Assert.Equal([(start, end)], Blocking(text, "Zqa Zqb Zqc Zqd Zqe Zqf Zqg Zqh Zqi Zqj"));

    [Fact]
    public void WordWithTwoLettersIsAPart() => Assert.Equal([(0, 2)], Blocking("zq [contato]", "Zq Zqw"));

    [Theory]
    [InlineData("Zqx Zqw [contato]", 0, 7, "Zqx Zqw", "Zqw Zqy")]
    [InlineData("[contato] Zqx Zqw", 10, 17, "Zqx Zqw", "Zqy Zqx")]
    [InlineData("Zqx Zqw [contato]", 0, 7, "Zqx Zqw Zqy", "Zqw Zqy")]
    [InlineData("[contato] Zqw Zqy", 10, 17, "Zqx Zqw Zqy", "Zqx Zqw")]
    public void PartInsideALongerFindingIsNotToldAgain(string text, int start, int end, params string[] names) => Assert.Equal([(start, end)], Blocking(text, names));

    /// <summary>A name inside a longer part is one finding with it, the longer, wherever in the part the name is.</summary>
    [Theory]
    [InlineData("Zqx Zqw [contato]", 0, 7, "Zqx", "Zqx Zqw Zqy")]
    [InlineData("[contato] Zqw Zqy", 10, 17, "Zqw", "Zqx Zqw Zqy")]
    [InlineData("Zqx Zqw [contato]", 0, 7, "Zqw", "Zqx Zqw Zqy")]
    [InlineData("[contato] Zqw Zqy", 10, 17, "Zqy", "Zqx Zqw Zqy")]
    [InlineData("Zqa Zqb Zqc [contato]", 0, 11, "Zqb", "Zqa Zqb Zqc Zqd")]
    public void NameInsideALongerPartIsNotToldAgain(string text, int start, int end, params string[] names) => Assert.Equal([(start, end)], Blocking(text, names));

    /// <summary>A name that goes past the end of the part is told whole.</summary>
    [Fact]
    public void NameThatOnlyOverlapsThePartIsStillTold() => Assert.Equal([(10, 17), (14, 21)], Blocking("[contato] Zqw Zqy Zqv", "Zqx Zqw Zqy", "Zqy Zqv"));

    /// <summary>The same letters come from two names, one of which writes as a single word what the other writes as two; the text is read by the one of more words, whichever comes last.</summary>
    [Theory]
    [InlineData("Zqx Zqw", 0, 7, "Zqx Zqw", "ZqxZqw")]
    [InlineData("Zqx Zqw [contato]", 0, 7, "Zqx Zqw Zqy", "ZqxZqw Zqy")]
    [InlineData("[contato] Zqx Zqw", 10, 17, "Zqy Zqx Zqw", "Zqy ZqxZqw")]
    public void NameOfMoreWordsCountsOverOneOfTheSameLetters(string text, int start, int end, params string[] names)
    {
        Assert.Equal([(start, end)], Blocking(text, names));
        Assert.Equal([(start, end)], Blocking(text, [.. Enumerable.Reverse(names)]));
    }

    /// <summary>A suspicion only warns, so that it hides no part that blocks.</summary>
    [Fact]
    public void SuspicionDoesNotHideThePartInsideIt() => Assert.Equal([(3, 6)], Blocking("oi zqx [contato]", "Oizqx", "Zqx Zqw"));

    /// <summary>A suspicion that starts at the word of a part is still told, since it warns of another name.</summary>
    [Fact]
    public void SuspicionIsToldBesideThePartFromTheSameWord() =>
        Assert.Equal(
            [ResidueKind.MapName, ResidueKind.SuspectedName],
            Found("oi zqx [contato]", Of("Oizqx", "Oi Zqx Zqw")).Select(finding => finding.Kind).Order());

    [Fact]
    public void FindingNeverReachesAcrossTheMarker() => Assert.Equal([(0, 3), (14, 17)], Blocking("Zqx [contato] Zqw [contato]", "Zqx Zqw Zqy"));

    [Fact]
    public void EveryContactOfTheTextIsLookedAt() => Assert.Equal([(0, 3), (17, 20), (44, 47)], Blocking("Zqx [contato] oi Zqx [contato] oi [contato] Zqw", "Zqx Zqw"));

    [Fact]
    public void PartOfANameOfAnotherConversationIsNotFound() =>
        Assert.Empty(Found("Zqx [contato]", Nothing with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [], [OtherItem] = ["Zqx Zqw"] } }));

    /// <summary>What the rule blocks of a common text with one word of a name beside a contact. A count over a set written for it, and not a frequency.</summary>
    [Fact]
    public void LooseWordOfANameBlocksOnlyOnTheSideTheCleaningLeavesIt()
    {
        var texts = JsonSerializer.Deserialize<LabelledFile>(Files.ReadAllText(Path.Combine(AppContext.BaseDirectory, "audit", "names-beside-contact.json")), JsonSerializerOptions.Web)!.Textos;

        Assert.All(texts, labelled => Assert.Equal((labelled.Texto, labelled.Bloqueia), (labelled.Texto, Blocking(Cleaned(labelled.Texto), labelled.Nome).Count > 0)));
        Assert.Equal((60, 33), (texts.Count, texts.Count(labelled => labelled.Bloqueia)));
    }

    private static AuditKnowledge Of(params string[] names) => Nothing with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = names } };

    private static IReadOnlyList<(int Start, int End)> Blocking(string text, params string[] names) =>
        [.. Found(text, Of(names)).Where(finding => finding is { Kind: ResidueKind.MapName, Blocks: true }).Select(finding => (finding.Start, finding.End))];

    private static string Cleaned(string raw)
    {
        var boundaries = new TextBoundaries();
        var steps = new SanitizationSteps([new IdentifierStep(boundaries), new DestinationsStep()]);
        return Assert.IsType<SanitizedText>(new Sanitizer(steps, boundaries).Sanitize(raw, []).Sanitized).Text;
    }

    private sealed record LabelledFile(IReadOnlyList<Labelled> Textos);

    private sealed record Labelled(string Categoria, string Texto, bool Bloqueia, string Nome = "Zqx Zqw");
}
