using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Ingestion.Contracts.Residue;
using Core.Ingestion.Sanitizing;
using Core.Tests.Support.Harness;
using CsCheck;
using static Core.Ingestion.Tests.Sanitizing.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>The audit finds whatever looks like an electronic address in what the step leaves, and how much common text it takes for one is counted over two sets written for it (decision 0110).</summary>
public sealed class AddressTracesTests
{
    private static readonly Lazy<IReadOnlyList<Labelled>> Set = new(() => [.. Read("at-signs.json"), .. Read("at-signs-provoked.json")]);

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
    [InlineData("zqx@123.invalid2x")]
    [InlineData("zqx@exemplo..invalid")]
    [InlineData("zqx@.exemplo.invalid")]
    [InlineData("zqx!@exemplo.invalid")]
    [InlineData("zqx@exemplo\u2013zqx.invalid")]
    [InlineData("zqx@exemplo.c0m")]
    [InlineData("(zqx!@exemplo.invalid),")]
    [InlineData("zqx\uFF20exemplo\uFF0Einvalid2x")]
    [InlineData("zqx@exemplo.in\u200Bvalid2x")]
    [InlineData("zqx@exemplo.\U00010400\U00010400invalid2x")]
    public void AddressTheStepLeavesIsFoundWhole(string address)
    {
        var text = $"foi \U0001F602 {address} ok";

        Assert.Equal(text, Left(text));
        Assert.Equal([address], Accused(text));
    }

    /// <summary>What the rule costs, as the decision 0110 declares: a price, a version, a room and a mention glued to a word have the form of an address.</summary>
    [Theory]
    [InlineData("3@8.50")]
    [InlineData("zqx@1.0.rc1")]
    [InlineData("sala@bloco.b2")]
    [InlineData("valeu!@zqx.oficial")]
    [InlineData("tod@s...vamos")]
    [InlineData("pt_core_news_md@3.8.0")]
    public void CommonTextWithTheFormOfAnAddressIsFoundToo(string text)
    {
        Assert.Equal(text, Left(text));
        Assert.Equal([text], Accused($"foi {text} ok"));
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
    public void AddressOutOfTheRuleIsNotFound(string address)
    {
        Assert.Equal(address, Left(address));
        Assert.Empty(Accused(address));
    }

    /// <summary>The apostrophes and "&amp;", which addresses in use hold, do not split the part before the at sign (#1646).</summary>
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

    /// <summary>What goes on from a name already complete, and is a domain too, leaves with it (#1646).</summary>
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

    /// <summary>An address between quotation marks is valid too: it stays with its at sign and is found.</summary>
    [Theory]
    [InlineData("\"zqx)zqw\"@exemplo.invalid")]
    [InlineData("\"zqx@zqw.zqx\"@exemplo.invalid")]
    public void QuotedAddressIsFound(string address) => Assert.Single(Accused(Left(address)));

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

    /// <summary>With any sign that joins the local part and any dash or low line in the domain, the address leaves whole or stays whole and is found.</summary>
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

            Assert.True(left.Contains(address, StringComparison.Ordinal) ? Accused(left).Exists(found => found.Contains(address, StringComparison.Ordinal)) : !Pieces.Any(piece => left.Contains(piece, StringComparison.Ordinal)), left);
        });
    }

    /// <summary>The one pass finds what the expression would, which is not used because it reads a run of at signs again from each.</summary>
    [Fact]
    [Trait("Kind", "Property")]
    public void OnePassFindsWhatTheExpressionDoes()
    {
        var piece = Gen.OneOf("a", "\u00E9", "7a", "@", "@", "\uFF20", "\uFE6B", ".", ".", "\uFF0E", " ", "\n", "-", "!", "\u200B");

        PropertyRunner.FromProcess().Check(piece.Array[0, 12].Select(string.Concat), text => Assert.Equal(HasTheForm(text), Accused(text).Count > 0));
    }

    /// <summary>Whatever is glued to the name of the domain, the step takes the address or the audit finds it.</summary>
    [Fact]
    [Trait("Kind", "Property")]
    public void NoAddressPassesBothTheStepAndTheAudit()
    {
        var local = Gen.OneOf("zqx", "ZQX.zqx", "zqx+2", "z_q-x", "\u00E7qx9", "zqx!", "(zqx)");
        var domain = Gen.OneOf("exemplo.invalid", "EXEMPLO.INVALID", "exemplo_zqx.invalid", "zqx-2.exemplo.invalid", "zqx.exemplo_zqx.invalid", "2zqx.invalid", "123.invalid", "exemplo..invalid", "exemplo\u2013zqx.invalid", "exemplo.c0m");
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
    [InlineData("vers\u00E3o", 8, 8)]
    [InlineData("pre\u00E7o", 8, 7)]
    [InlineData("lugar", 8, 7)]
    [InlineData("data", 8, 0)]
    [InlineData("arroba no lugar da vogal", 7, 7)]
    [InlineData("palavra com h\u00EDfen", 8, 8)]
    [InlineData("men\u00E7\u00E3o", 8, 3)]
    [InlineData("arquivo ou solto", 7, 6)]
    [InlineData("letra depois do algarismo", 8, 8)]
    [InlineData("tra\u00E7o depois do final", 8, 8)]
    [InlineData("n\u00FAmero no in\u00EDcio do dom\u00EDnio", 8, 8)]
    [InlineData("sublinhado no dom\u00EDnio", 8, 8)]
    [InlineData("pontos seguidos no dom\u00EDnio", 8, 8)]
    [InlineData("sinal antes da arroba", 8, 8)]
    [InlineData("final com algarismo no meio ou curto", 8, 8)]
    [InlineData("outra escrita", 8, 7)]
    [InlineData("data colada que sai sozinha", 8, 8)]
    [InlineData("provoca\u00E7\u00E3o: sinal", 11, 11)]
    [InlineData("provoca\u00E7\u00E3o: tra\u00E7o", 10, 10)]
    [InlineData("provoca\u00E7\u00E3o: pontos", 10, 10)]
    [InlineData("provoca\u00E7\u00E3o: data", 9, 9)]
    public void WhatTheAuditFindsInTheSetsIsCounted(string category, int held, int found)
    {
        var left = Set.Value.Where(labelled => labelled.Categoria == category).Select(labelled => Left(labelled.Texto)).Where(HoldsAt).ToList();

        Assert.Equal((held, found), (left.Count, left.Count(text => Accused(text).Count > 0)));
    }

    /// <summary>The rate the decision 0110 declares: the common texts the audit takes for an address and the addresses it finds.</summary>
    [Theory]
    [InlineData("at-signs.json", false, 64, 46)]
    [InlineData("at-signs-provoked.json", false, 42, 40)]
    [InlineData("at-signs.json", true, 72, 71)]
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

    private static bool HasTheForm(string text) =>
        Regex.IsMatch(text.Replace("\u200B", string.Empty, StringComparison.Ordinal), @"\S[@\uFF20\uFE6B]\S*[.\uFF0E][\p{L}\p{Nd}]", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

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
