using System.Text.Json;
using Core.Ingestion.Contracts.Residue;
using Core.Ingestion.Sanitizing;
using Core.Tests.Support.Harness;
using CsCheck;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>The audit finds by a narrow rule the electronic address the step leaves, and what it lets go and takes by mistake is counted over two sets written for it (decision 0119).</summary>
public sealed class AddressTracesTests
{
    private static readonly Lazy<IReadOnlyList<Labelled>> Set = new(() => [.. Read("at-signs.json"), .. Read("at-signs-provoked.json")]);

    /// <summary>The addresses of the sets the audit lets go, as the decision 0119 and the architecture 006 list them.</summary>
    internal static readonly string[] Unseen =
    [
        "zqx@123.invalid2x", "zqx@360.invalid-zqx", "zqx@v2.invalid2x", "zqx@192.0.2.1", "zqx@24.invalid14", "zqx@v8.invalid220V", "zqx@99.exemplo.invalid2-zqx", "zqx@1.invalid2mais",
        "zqx@exemplo..invalid", "zqx@zqx..exemplo.invalid", "zqx@exemplo...invalid", "zqx@..exemplo.invalid", "zqx@exemplo..invalid2x", "zqx@exemplo..invalid,", "zqx.zqx@exemplo..invalid", "zqx@.exemplo.invalid",
        "zqx!@exemplo.invalid", "zqx#@exemplo.invalid", "(zqx)@exemplo.invalid", "\"zqx\"@exemplo.invalid", "zqx*@exemplo.invalid", "zqx'@exemplo.invalid", "zqx~@exemplo.invalid2x", "zqx$@exemplo.invalid",
        "zqx@exemplo.c0m", "zqx@exemplo.1nvalid", "zqx@exemplo.x2", "zqx@exemplo.i", "zqx@exemplo.n3t", "zqx@exemplo.i14h30",
        "zqx@exemplo\u2013zqx.invalid", "zqx@zqx\u2014exemplo.invalid", "zqx@exemplo\u2010zqx.invalid2x", "zqx@exemplo\u3002invalid",
        "zqx!@exemplo.invalid[data]", "zqx#@exemplo.invalid[data]", "zqx@exemplo..invalid[data]", "zqx@exemplo\u2013zqx.invalid[data]"
    ];

    private static readonly Gen<string> Few = Gen.OneOf("", "", "\u200B", "\u00AD");

    [Theory]
    [InlineData("zqx@exemplo.invalid2x")]
    [InlineData("zqx@exemplo.invalid2-zqx")]
    [InlineData("zqx@exemplo.invalid-zqx")]
    [InlineData("zqx@exemplo.invalid220V")]
    [InlineData("zqx@exemplo.invalid12345678kg")]
    [InlineData("zqx@exemplo.invalid98765-4321kg")]
    [InlineData("zqx@exemplo.invalid2\u00BA")]
    [InlineData("zqx@exemplo_zqx.invalid")]
    [InlineData("zqx@zqx_zqx.exemplo.invalid2x")]
    [InlineData("zqx.zqx+zqx@v2zqx.invalid2x")]
    [InlineData("zqx@v.invalid2x")]
    [InlineData("(zqx@exemplo_zqx.invalid),")]
    [InlineData("valeu!zqx@exemplo_zqx.invalid..ok")]
    [InlineData("zqx.@exemplo_zqx.invalid")]
    [InlineData("zqx_@exemplo_zqx.invalid")]
    [InlineData("zqx%@exemplo_zqx.invalid")]
    [InlineData("zqx+@exemplo_zqx.invalid")]
    [InlineData("zqx-@exemplo_zqx.invalid")]
    [InlineData("zqx@2zqx.invalid2x")]
    [InlineData("zqx@exemplo_zqx.1.invalid2x")]
    [InlineData("zqx\uFF20exemplo\uFF0Einvalid2x")]
    [InlineData("zqx\uFE6Bexemplo_zqx.invalid")]
    [InlineData("zqx@exemplo\uFF12.invalid2x")]
    [InlineData("zqx@exemplo.in\u200Bvalid2x")]
    [InlineData("zqx@\u200Bexemplo_zqx.invalid")]
    [InlineData("zqx\u200B@exemplo_zqx.invalid")]
    [InlineData("zqx@exemplo.i\u200Bnvalid2x")]
    [InlineData("zqx@exemplo.\U00010400\U00010400invalid2x")]
    public void AddressTheStepLeavesIsFoundWhole(string address)
    {
        var text = $"foi \U0001F602 {address} ok";

        Assert.Equal(text, Left(text));
        Assert.Equal([address], Accused(text));
    }

    /// <summary>The audit lets go the addresses listed, one by one, and no other of the sets.</summary>
    [Fact]
    public void AddressesOfTheSetsThatPassUnseenAreTheOnesListed()
    {
        Assert.Equal(38, Unseen.Length);
        Assert.Equal(Unseen.Order(StringComparer.Ordinal), StretchesOf(isAddress: true, isFound: false).Order(StringComparer.Ordinal));
        Assert.All(Unseen, address => Assert.Empty(Accused($"foi {address} ok")));
    }

    /// <summary>What the rule costs, as the decision 0119 declares: the common texts of the sets it takes for an address, these and no other.</summary>
    [Fact]
    public void CommonTextsOfTheSetsTakenForAnAddressAreTheOnesListed()
    {
        string[] listed =
        [
            "zqx@beta.rc1-x", "zqx@next.alpha2b", "plant\u00E3o@ala.norte-b", "prova@bloco.sul2b", "alun@s.vcs2a", "bem-vind@s.segunda-feira", "tod@s.guarda-chuva", "menin@s.sexta-feira",
            "car@s.p\u00F3s-gradua\u00E7\u00E3o", "amig@s.bem-te-vi", "alun@s.quarta-feira", "logo@3x.mp4-final", "tela@1x.png2x", "fundo@tela.webp-novo"
        ];

        Assert.Equal(listed.Order(StringComparer.Ordinal), StretchesOf(isAddress: false, isFound: true).Order(StringComparer.Ordinal));
        Assert.All(listed, text => Assert.Equal([text], Accused($"foi {text} ok")));
    }

    /// <summary>A price, a version, a room and a mention glued to a word stop nothing.</summary>
    [Theory]
    [InlineData("3@8.50")]
    [InlineData("zqx@1.0.rc1")]
    [InlineData("zqx@V3.beta2")]
    [InlineData("sala@bloco.b2")]
    [InlineData("valeu!@zqx.oficial")]
    [InlineData("tod@s...vamos")]
    [InlineData("pt_core_news_md@3.8.0")]
    public void CommonTextOutOfTheRuleIsNotFound(string text)
    {
        Assert.Equal(text, Left(text));
        Assert.Empty(Accused($"foi {text} ok"));
    }

    /// <summary>What still passes unseen, as the architecture 006 declares.</summary>
    [Theory]
    [InlineData("zqx@exemplo\u3002invalid")]
    [InlineData("zqx@exemplo\u2024invalid")]
    [InlineData("zqx arroba exemplo ponto invalid")]
    [InlineData("zqx(at)exemplo.invalid")]
    [InlineData("zqx @exemplo.invalid")]
    [InlineData("zqx@ exemplo.invalid")]
    [InlineData("zqx@exemplo .invalid")]
    [InlineData("zqx@exemplo. invalid")]
    [InlineData("zqx@exem plo.invalid")]
    [InlineData("zqx@exem\nplo.invalid")]
    [InlineData("zqx@exemplo")]
    [InlineData("zqx@exemplo.-invalid")]
    [InlineData("zqx@exemplo\u00B7zqx.invalid")]
    [InlineData("zqx@exemplo/zqx.invalid")]
    [InlineData("zqx@exemplo\u093E_zqx.invalid")]
    [InlineData("zqx@exemplo\u093E.invalid2x")]
    [InlineData("zqx@exemplo_zqx.\u0930\u093E\u0924\u092D")]
    [InlineData("zqx\u093E@exemplo_zqx.invalid")]
    public void AddressOutOfTheRuleIsNotFound(string address)
    {
        Assert.Equal(address, Left(address));
        Assert.Empty(Accused(address));
    }

    /// <summary>The apostrophes and "&amp;", which addresses in use hold, do not split the part before the at sign.</summary>
    [Theory]
    [InlineData("&")]
    [InlineData("'")]
    [InlineData("\u2019")]
    [InlineData("\u00B4")]
    public void SignInsideTheLocalPartLeavesWithTheAddress(string sign)
    {
        Assert.Equal("foi [contato] ok", Left($"foi zqx{sign}zqw@exemplo.invalid ok"));
        Assert.Equal("foi [contato] ok", Left($"foi zqx{sign}\u200B{sign}zqw{sign}z.@exemplo.invalid ok"));
        Assert.Equal($"foi {sign}[contato]{sign} ok", Left($"foi {sign}zqx@exemplo.invalid{sign} ok"));
    }

    /// <summary>The other signs the standards allow there (RFC 5322 and RFC 6531) are the ones common text glues words with: what comes before them stays, and passes unseen, as the architecture 006 declares.</summary>
    [Theory]
    [InlineData("!")]
    [InlineData("#")]
    [InlineData("$")]
    [InlineData("*")]
    [InlineData("/")]
    [InlineData("=")]
    [InlineData("?")]
    [InlineData("^")]
    [InlineData("`")]
    [InlineData("{")]
    [InlineData("|")]
    [InlineData("}")]
    [InlineData("~")]
    [InlineData("\u00B7")]
    [InlineData("\u2026")]
    [InlineData("\u201D")]
    [InlineData("\u2014")]
    [InlineData("\U0001F602")]
    public void RareSignInsideTheLocalPartSplitsTheAddress(string sign)
    {
        var left = Left($"foi zqx{sign}zqw@exemplo.invalid ok");

        Assert.Equal($"foi zqx{sign}[contato] ok", left);
        Assert.Empty(Accused(left));
    }

    /// <summary>What goes on from a name already complete, and is a domain too, leaves with it.</summary>
    [Theory]
    [InlineData("zqx@sub.exemplo_zqx.invalid", "[contato]")]
    [InlineData("zqx@sub.exemplo__zqx.invalid2", "[contato]")]
    [InlineData("zqx@sub.exemplo_.invalid", "[contato]")]
    [InlineData("zqx@sub.exemplo\u2013zqx.invalid", "[contato]")]
    [InlineData("zqx@sub.exemplo_2.invalid14h30", "[contato]14h30")]
    [InlineData("zqx@sub.exemplo_zqx.invalid2x", "[contato]2x")]
    [InlineData("zqx@zqx.sub.exemplo-zqx_zqx.invalid", "[contato]")]
    [InlineData("zqx@sub.exemplo.invalid2x_zqx.invalid", "[contato]")]
    [InlineData("zqx@exemplo.zqx.invalid2x", "[contato]2x")]
    [InlineData("zqx@sub.exemplo.invalid-zqx", "[contato]-zqx")]
    [InlineData("zqx@sub.exemplo.invalid7mar2024", "[contato][data]")]
    [InlineData("zqx@sub.exemplo_zqx.zq", "[contato]")]
    [InlineData("zqx@sub.exemplo_zqx.invalid12/03", "[contato][data]")]
    [InlineData("zqx@exemplo.zqx.xn--zqx", "[contato]")]
    [InlineData("zqx@sub.exemplo.XN--90, zqx", "[contato], zqx")]
    [InlineData("zqx@exemplo.xn--90", "[contato]")]
    [InlineData("zqx@exemplo.xn--90zqx-2", "[contato]")]
    [InlineData("zqx@sub.exemplo.xn--zqx_ok", "[contato]_ok")]
    [InlineData("zqx@sub.zqx\u00B7zqw.invalid", "[contato]")]
    [InlineData("zqx@sub.exemplo\u3002invalid", "[contato]")]
    [InlineData("zqx@sub.exemplo\uFF61invalid", "[contato]")]
    [InlineData("zqx@exemplo.\u0930\u093E\u0924\u092D", "[contato]")]
    [InlineData("zqx@exemplo\u093Ezqx.invalid", "[contato]")]
    [InlineData("zqx@sub.exemplo.\u0930\u093E\u0924\u092D", "[contato]")]
    public void RestOfTheDomainLeavesWithTheAddress(string address, string left) => Assert.Equal($"foi {left} ok", Left($"foi {address} ok"));

    /// <summary>What is glued to an address and is no part of it stays, and so does the at sign of another text.</summary>
    [Theory]
    [InlineData("zqx@exemplo.invalid_zqx", "[contato]_zqx")]
    [InlineData("zqx@exemplo.invalid\u2013zqx", "[contato]\u2013zqx")]
    [InlineData("zqx@exemplo.invalid\u201314h30", "[contato]\u201314h30")]
    [InlineData("zqx@exemplo.invalid.e depois", "[contato].e depois")]
    [InlineData("zqx@zqx.invalid/zqw'zqx@exemplo.invalid", "[contato]/[contato]")]
    [InlineData("tod@s/zqw'zqx@exemplo.invalid", "tod@s/[contato]")]
    [InlineData("zqx@exemplo.invalid-x/zqw'zqx@exemplo.invalid", "zqx@exemplo.invalid-x/[contato]")]
    public void WhatIsGluedToTheAddressStays(string text, string left) => Assert.Equal(left, Left(text));

    /// <summary>What the wider reading costs, as the architecture 006 declares: the word a sign glues to a contact leaves with it. A count over a set written for it, and not a frequency.</summary>
    [Fact]
    public void WordGluedToAnAddressByASignLeavesWithIt()
    {
        var texts = Read("at-signs-glued.json");

        Assert.All(texts, labelled => Assert.Equal(labelled.Depois, Left(labelled.Texto)));
        Assert.Equal((40, 16), (texts.Count, texts.Count(labelled => labelled.Antes != labelled.Depois)));
    }

    /// <summary>A date, a telephone or a name of two words glued to the address by a sign that joins leaves only in part, or under the one marker, as the architecture 006 declares.</summary>
    [Theory]
    [InlineData("12 de mar\u00E7o&zqx@exemplo.invalid", "12 de [contato]")]
    [InlineData("mar\u00E7o de 1990'zqx@exemplo.invalid", "mar\u00E7o de [contato]")]
    [InlineData("7 de mar\u00E7o de 2024&zqx@exemplo.invalid", "[data] de [contato]")]
    [InlineData("zqx@exemplo.invalid_12.mar.1980", "[contato].1980")]
    [InlineData("zqx@exemplo.xn--zqx12/03", "[contato]/03")]
    [InlineData("11 98765-4321&zqx@exemplo.invalid", "[contato]")]
    [InlineData("Zqx Zqw'zqk@exemplo.invalid", "Zqx [contato]")]
    [InlineData("Zqx Zqw&zqk@exemplo.invalid", "Zqx [contato]")]
    [InlineData("zqx@exemplo.invalid.Zqx-Zqw", "[contato]-Zqw")]
    [InlineData("zqx@exemplo.invalid_zqk.Zqx Zqw", "[contato] Zqw")]
    public void WhatAJoiningSignGluesToTheAddressLeavesInPart(string text, string left) => Assert.Equal(left, Left(text));

    /// <summary>The name the entrance marked in the message leaves whole with the address, whatever its case, its words and its side.</summary>
    [Theory]
    [InlineData("Zqx de Zqw&zqk@exemplo.invalid ok", 0, 10)]
    [InlineData("zqx zqw zqk'zqk@exemplo.invalid ok", 0, 11)]
    [InlineData("zqx@exemplo.invalid.Zqx-Zqw ok", 20, 27)]
    [InlineData("zqx@exemplo.invalid_zqk.Zqx Zqw ok", 24, 31)]
    public void MarkedNameGluedToTheAddressLeavesWholeWithIt(string text, int start, int end) =>
        Assert.Equal("[contato] ok", Sanitized(Sanitizer([.. StepConformance.Registered()]), text, Pseudonymized(start, end)).Text);

    /// <summary>A date or a telephone that any other sign glues to the address keeps its own reading.</summary>
    [Theory]
    [InlineData("12/03/zqx@exemplo.invalid", "[data]/[contato]")]
    [InlineData("12 de mar\u00E7o/zqx@exemplo.invalid", "[data]/[contato]")]
    [InlineData("7 de mar\u00E7o de 2024/zqx@exemplo.invalid", "[data]/[contato]")]
    [InlineData("11 98765-4321/zqx@exemplo.invalid", "[contato]/[contato]")]
    [InlineData("valeu!zqx@exemplo.invalid", "valeu![contato]")]
    public void WhatAnotherSignGluesToTheAddressIsReadApart(string text, string left) => Assert.Equal(left, Left(text));

    /// <summary>The numbered domain between brackets (RFC 5321, 4.1.3) is not taken for a document that leaves the rest of the address unseen.</summary>
    [Theory]
    [InlineData("zqx@[192.0.2.1]", "[contato]")]
    [InlineData("zqx@[192.168.100.200], ok", "[contato], ok")]
    [InlineData("zqx'zqw@[IPv6:2001:db8::1] ok", "[contato] ok")]
    [InlineData("zqx@[1.2]", "zqx@[1.2]")]
    [InlineData("zqx@[ok]", "zqx@[ok]")]
    [InlineData("zqx@[...]", "zqx@[...]")]
    [InlineData("zqx@[1..2.3]", "zqx@[1..2.3]")]
    [InlineData("zqx@[192.0.2.1", "zqx@[192.0.2.1")]
    [InlineData("@[192.0.2.1]", "@[192.0.2.1]")]
    public void AddressAtANumberedDomainLeavesWhole(string text, string left) => Assert.Equal(left, Left(text));

    /// <summary>An address between quotation marks is valid too: its at sign comes after a sign out of the rule, so it stays and passes unseen, as the architecture 006 declares.</summary>
    [Theory]
    [InlineData("\"zqx)zqw\"@exemplo.invalid", "\"zqx)zqw\"@exemplo.invalid")]
    [InlineData("\"zqx@zqw.zqx\"@exemplo.invalid", "\"[contato]\"@exemplo.invalid")]
    public void QuotedAddressIsNotFound(string address, string left) => PieceOfAnAddressTheStepTakesInPartIsNotFound(address, left);

    /// <summary>The pieces that still pass unseen, as the architecture 006 declares.</summary>
    [Theory]
    [InlineData("zqx)zqw@exemplo.invalid", "zqx)[contato]")]
    [InlineData("zqx@exemplo.zqx&zqx.invalid", "[contato]&zqx.invalid")]
    [InlineData("zqx@exemplo.zqx..zqx.invalid", "[contato]..zqx.invalid")]
    [InlineData("zqx@exemplo.zqx.c0m", "[contato].c0m")]
    [InlineData("zqx@exemplo.zqx.c", "[contato].c")]
    [InlineData("zqx@zqw@exemplo.invalid", "zqx@[contato]")]
    [InlineData("@zqw'zqx@exemplo.invalid", "@zqw'[contato]")]
    [InlineData("\"zqx\"@[192.168.100.200]", "\"zqx\"@[[documento]]")]
    [InlineData("zqx!@[192.168.100.200]", "zqx!@[[documento]]")]
    [InlineData("zqx!@[IPv6:2001:db8::1]", "zqx!@[IPv6:2001:db8::1]")]
    [InlineData("zqx\u00A0zqw@exemplo.invalid", "zqx\u00A0[contato]")]
    public void PieceOfAnAddressTheStepTakesInPartIsNotFound(string address, string left)
    {
        Assert.Equal(left, Left(address));
        Assert.Empty(Accused(left));
    }

    /// <summary>With any sign that joins the local part and any dash or low line in the domain, the address leaves whole or stays whole, and is found when it is of the rule.</summary>
    [Fact]
    [Trait("Kind", "Property")]
    public void NoPieceOfAnAddressStaysUnseen()
    {
        var sign = Gen.OneOf("&", "'", "\u2019", "\u00B4", "\u0301", ".", "-", "_", "+", "%");
        var join = Gen.OneOf(".", ".", ".", "-", "_", "__", "\u2013", "_.", "-_", "\u00B7", "\u093E", "\u3002", "\uFF61");
        var name = Gen.OneOf("invalid", "invalid", "xn--zqe", "xn--90", "\u0930\u093E\u0924\u092D");
        var local = Gen.Select(sign, sign, Gen.OneOf("", "", "!", "'", "\u00B7")).Select((first, second, last) => $"zqx{first}zqw{second}zqk{last}");
        var domain = Gen.Select(join, join, join, name).Select((first, second, third, last) => $"zqa{first}zqb{second}zqc{third}zqd.{last}");
        var glued = Gen.OneOf("", "2", "2x", "-ok", "_ok", "14h30", ", ok");

        PropertyRunner.FromProcess().Check(Gen.Select(local, domain, glued), generated =>
        {
            var address = $"{generated.Item1}@{generated.Item2}";
            var left = Left($"foi {address}{generated.Item3} ok");

            Assert.True(
                left.Contains(address, StringComparison.Ordinal)
                    ? Accused(left).Exists(found => found.Contains(address, StringComparison.Ordinal)) == IsOfTheRule(address)
                    : !Pieces.Any(piece => left.Contains(piece, StringComparison.Ordinal)),
                left);
        });
    }

    /// <summary>In what the step leaves, the audit finds the stretches that are of the rule, read here part by part, and no other.</summary>
    [Fact]
    [Trait("Kind", "Property")]
    public void OnlyWhatIsOfTheRuleIsFound() => FindsOnlyWhatIsOfTheRule(PropertyRunner.FromProcess());

    /// <summary>The draw that put a character nobody sees at the edge of a stretch, replayed.</summary>
    [Fact]
    public void DrawWithACharacterNobodySeesAtTheEdgeIsReplayed() =>
        FindsOnlyWhatIsOfTheRule(new PropertyRunner(name => name == PropertyRunner.SeedVariable ? "5_DyEXsHiaTa" : null, PropertyBudget.Declared with { Cases = 1 }, _ => { }));

    /// <summary>What is found covers the address from the first to the last character seen: one nobody sees stays out of it at the edge, and in it in the middle.</summary>
    [Theory]
    [InlineData("_ \u200Bab@_17aab.ab", "ab@_17aab.ab")]
    [InlineData("_ ab@_17aab.ab\u200B", "ab@_17aab.ab")]
    [InlineData("_ \u200B\u200Bab@_17\u200Baab.ab\u200B _", "ab@_17\u200Baab.ab")]
    public void CharacterNobodySeesAtTheEdgeIsOutOfWhatIsFound(string text, string found)
    {
        Assert.Equal(text, Left(text));
        Assert.Equal([found], Accused(text));
    }

    private static void FindsOnlyWhatIsOfTheRule(PropertyRunner runner)
    {
        var piece = Gen.OneOf("a", "\u00E9", "7a", "ab", "1", "v", "@", "@", "\uFF20", "\uFE6B", ".", ".", "\uFF0E", " ", "\n", "-", "_", "!", "\u2013", "\u200B");

        runner.Check(piece.Array[0, 12].Select(string.Concat), text =>
        {
            var left = Left(text);

            Assert.Equal(left.Split([" ", "\n"], StringSplitOptions.None).Where(IsOfTheRule).Select(stretch => stretch.Trim('\u200B')), Accused(left));
        });
    }

    /// <summary>Whatever is glued to the name of a domain of the rule, the step takes the address or the audit finds it.</summary>
    [Fact]
    [Trait("Kind", "Property")]
    public void NoAddressPassesBothTheStepAndTheAudit()
    {
        var local = Gen.OneOf("zqx", "ZQX.zqx", "zqx+2", "z_q-x", "\u00E7qx9");
        var domain = Gen.OneOf("exemplo.invalid", "EXEMPLO.INVALID", "exemplo_zqx.invalid", "zqx-2.exemplo.invalid", "zqx.exemplo_zqx.invalid", "2zqx.invalid");
        var glued = Gen.Select(Gen.OneOf("", "-", "--", "_"), Gen.String[Gen.Char["0123456789"], 0, 12], Gen.OneOf("", "-", "_"), Gen.OneOf("x", "V", "zqx", "kg", "h", "\u00BA", "mais", "mar", "reais", ""))
            .Select((lead, digits, middle, letters) => lead + digits + middle + letters);

        PropertyRunner.FromProcess().Check(Gen.Select(local, Few, domain, Few, glued), generated =>
        {
            var (before, first, name, second, after) = generated;
            var left = Left($"foi {before}{first}@{second}{name}{first}{after} ok");

            Assert.True(!left.Contains('@', StringComparison.Ordinal) || Accused(left).Any(found => found.Contains('@', StringComparison.Ordinal)));
        });
    }

    /// <summary>By category, over what the step leaves of the sets: the texts that still hold an at sign and those the audit finds. A count over sets written for it, and not a frequency in real conversations.</summary>
    [Theory]
    [InlineData("vers\u00E3o", 8, 2)]
    [InlineData("pre\u00E7o", 8, 0)]
    [InlineData("lugar", 8, 2)]
    [InlineData("data", 7, 0)]
    [InlineData("arroba no lugar da vogal", 7, 1)]
    [InlineData("palavra com h\u00EDfen", 8, 6)]
    [InlineData("men\u00E7\u00E3o", 8, 0)]
    [InlineData("arquivo ou solto", 7, 3)]
    [InlineData("letra depois do algarismo", 8, 8)]
    [InlineData("tra\u00E7o depois do final", 8, 8)]
    [InlineData("n\u00FAmero no in\u00EDcio do dom\u00EDnio", 8, 0)]
    [InlineData("sublinhado no dom\u00EDnio", 8, 8)]
    [InlineData("pontos seguidos no dom\u00EDnio", 8, 0)]
    [InlineData("sinal antes da arroba", 8, 0)]
    [InlineData("final com algarismo no meio ou curto", 8, 2)]
    [InlineData("outra escrita", 8, 4)]
    [InlineData("data colada que sai sozinha", 7, 3)]
    [InlineData("provoca\u00E7\u00E3o: sinal", 11, 0)]
    [InlineData("provoca\u00E7\u00E3o: tra\u00E7o", 10, 0)]
    [InlineData("provoca\u00E7\u00E3o: pontos", 10, 0)]
    [InlineData("provoca\u00E7\u00E3o: data", 9, 0)]
    public void WhatTheAuditFindsInTheSetsIsCounted(string category, int held, int found)
    {
        var left = Set.Value.Where(labelled => labelled.Categoria == category).Select(labelled => Left(labelled.Texto)).Where(HoldsAt).ToList();

        Assert.Equal((held, found), (left.Count, left.Count(text => Accused(text).Count > 0)));
    }

    /// <summary>The rate the decision 0119 declares, less the address the step now takes whole with the date in it: the common texts the audit takes for an address and the addresses it finds.</summary>
    [Theory]
    [InlineData("at-signs.json", false, 64, 14)]
    [InlineData("at-signs-provoked.json", false, 42, 0)]
    [InlineData("at-signs.json", true, 72, 33)]
    public void WhatTheAuditFindsInEachSetIsCounted(string file, bool isAddress, int texts, int found)
    {
        var left = Read(file).Where(labelled => labelled.Endereco == isAddress).Select(labelled => Left(labelled.Texto)).ToList();

        Assert.Equal((texts, found), (left.Count, left.Count(text => Accused(text).Count > 0)));
    }

    /// <summary>The synthetic bases there were before the set prove nothing of the rule: one text holds an at sign, and the step takes its address.</summary>
    [Fact]
    public void BasesBeforeTheSetHoldOneAddressTheStepTakes()
    {
        var texts = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "bases"), "*.json").SelectMany(file => Texts(JsonDocument.Parse(File.ReadAllText(file)).RootElement)).ToList();

        var left = Left(Assert.Single(texts, HoldsAt));
        Assert.Empty(Accused(left));
    }

    /// <summary>What every label the property writes holds one of.</summary>
    private static readonly string[] Pieces = ["zq", "invalid", "xn", "90", "\u092D", "\u0924"];

    private static bool HoldsAt(string text) => text.IndexOfAny(['@', '\uFF20', '\uFE6B']) >= 0;

    /// <summary>Whether the text holds an address of the rule as the decision 0119 words it.</summary>
    private static bool IsOfTheRule(string text)
    {
        var plain = text.Replace("\u200B", string.Empty, StringComparison.Ordinal).Replace('\uFF20', '@').Replace('\uFE6B', '@').Replace('\uFF0E', '.');
        return Enumerable.Range(1, Math.Max(0, plain.Length - 1)).Any(at => plain[at] == '@' && (char.IsLetterOrDigit(plain[at - 1]) || "._%+-".Contains(plain[at - 1], StringComparison.Ordinal)) && IsDomain(plain[(at + 1)..]));
    }

    private static bool IsDomain(string rest)
    {
        var labels = string.Concat(rest.TakeWhile(letter => char.IsLetterOrDigit(letter) || letter is '.' or '_' or '-')).Split('.');
        var number = labels[0].StartsWith('v') || labels[0].StartsWith('V') ? labels[0][1..] : labels[0];
        return (number.Length == 0 || !number.All(char.IsDigit)) && labels.TakeWhile(label => label.Length > 0).Skip(1).Any(label => label.Length > 1 && label[..2].All(char.IsLetter));
    }

    /// <summary>The words of the sets that hold an at sign once the step has read the text, of those the audit finds something in or of those it does not.</summary>
    private static IEnumerable<string> StretchesOf(bool isAddress, bool isFound) => Set.Value.Where(labelled => labelled.Endereco == isAddress)
        .Select(labelled => Left(labelled.Texto)).Where(HoldsAt).Where(left => Accused(left).Count > 0 == isFound).Select(left => Assert.Single(left.Split(' '), HoldsAt));

    private static string Left(string raw) => Sanitized(Sanitizer([.. StepConformance.Registered()]), raw).Text;

    private static List<string> Accused(string text) =>
        [.. new ResidueForms(Boundaries).Find(text).Where(span => span.Kind == ResidueKind.Contact).Select(span => Cut(text, span.Start, span.End))];

    private static IEnumerable<string> Texts(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Texts),
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property =>
            property.Name is "texto" or "text" or "sentence" && property.Value.ValueKind == JsonValueKind.String ? Enumerable.Repeat(property.Value.GetString()!, 1) : Texts(property.Value)),
        _ => [],
    };

    private static IReadOnlyList<Labelled> Read(string file) =>
        JsonSerializer.Deserialize<LabelledFile>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "audit", file)), JsonSerializerOptions.Web)?.Textos ?? throw new InvalidOperationException("The set is empty.");

    private sealed record LabelledFile(IReadOnlyList<Labelled> Textos);

    private sealed record Labelled(string Categoria, bool Endereco, string Texto, string? Antes = null, string? Depois = null);
}
