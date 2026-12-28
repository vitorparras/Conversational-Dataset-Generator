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

    /// <summary>A sign the standard of the electronic address allows, or the apostrophe a keyboard writes for one, does not split the part before the at sign (#1646).</summary>
    [Theory]
    [InlineData("!")]
    [InlineData("#")]
    [InlineData("$")]
    [InlineData("&")]
    [InlineData("'")]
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
    [InlineData("\u2019")]
    [InlineData("\u00B4")]
    public void SignInsideTheLocalPartLeavesWithTheAddress(string sign)
    {
        Assert.Equal("foi [contato] ok", Left($"foi zqx{sign}zqw@exemplo.invalid ok"));
        Assert.Equal("foi [contato] ok", Left($"foi zqx{sign}\u200B{sign}zqw{sign}z.@exemplo.invalid ok"));
        Assert.Equal($"foi {sign}[contato]{sign} ok", Left($"foi {sign}zqx@exemplo.invalid{sign} ok"));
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
        Assert.Equal((32, 31), (texts.Count, texts.Count(labelled => labelled.Antes != labelled.Depois)));
    }

    /// <summary>The pieces that still pass unseen, as the architecture 006 declares.</summary>
    [Theory]
    [InlineData("zqx)zqw@exemplo.invalid", "zqx)[contato]")]
    [InlineData("zqx@exemplo.zqx&zqx.invalid", "[contato]&zqx.invalid")]
    [InlineData("zqx@exemplo.zqx..zqx.invalid", "[contato]..zqx.invalid")]
    [InlineData("zqx@exemplo.zqx.c0m", "[contato].c0m")]
    [InlineData("zqx@zqw@exemplo.invalid", "zqx@[contato]")]
    public void PieceOfAnAddressTheStepTakesInPartIsNotFound(string address, string left)
    {
        Assert.Equal(left, Left(address));
        Assert.Empty(Accused(left));
    }

    /// <summary>With any allowed sign in the local part and any dash or low line in the domain, the address leaves whole or stays whole and is found.</summary>
    [Fact]
    [Trait("Kind", "Property")]
    public void NoPieceOfAnAddressStaysUnseen()
    {
        var sign = Gen.OneOf("!", "#", "$", "&", "'", "*", "/", "=", "?", "^", "`", "{", "|", "}", "~", "\u2019", "\u00B4", ".", "-", "_", "+", "%");
        var join = Gen.OneOf(".", ".", ".", "-", "_", "__", "\u2013", "_.", "-_");
        var local = Gen.Select(sign, sign, Gen.OneOf("", "", "!", "'")).Select((first, second, last) => $"zqx{first}zqw{second}zqk{last}");
        var domain = Gen.Select(join, join, join).Select((first, second, third) => $"zqa{first}zqb{second}zqc{third}zqd.invalid");
        var glued = Gen.OneOf("", "2", "2x", "-ok", "_ok", "14h30", ", ok");

        PropertyRunner.FromProcess().Check(Gen.Select(local, domain, glued), generated =>
        {
            var address = $"{generated.Item1}@{generated.Item2}";
            var left = Left($"foi {address}{generated.Item3} ok");

            Assert.True(left.Contains(address, StringComparison.Ordinal) ? Accused(left).Exists(found => found.Contains(address, StringComparison.Ordinal)) : !left.Contains("zq", StringComparison.Ordinal), left);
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
