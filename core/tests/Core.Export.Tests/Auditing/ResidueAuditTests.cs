using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Export.Auditing;
using Core.Export.Tests.Writing;
using Core.Export.Writing;
using Core.Ingestion.Contracts.Residue;
using Core.Ingestion.Sanitizing;
using static Core.Export.Tests.Auditing.Auditing;

namespace Core.Export.Tests.Auditing;

/// <summary>What the audit stops and what it only tells, in every file that would leave.</summary>
public sealed class ResidueAuditTests
{
    [Theory]
    [InlineData("zqx 000.000.000-01 zqx", 4, 18)]
    [InlineData("zqx 00.000.000/0000-01 zqx", 4, 22)]
    [InlineData("\U0001F602 000\u200B.000 000-01", 2, 17)]
    [InlineData("zqx QZX-0A00", 4, 12)]
    [InlineData("zqx ZQX\uFF0E1234", 4, 12)]
    public void PlantedDocumentBlocks(string text, int start, int end)
    {
        var finding = Assert.Single(Found(text));

        Assert.Equal(new ResidueFinding("itens.jsonl", 1, 3, Item, start, end, ResidueKind.Document, Blocks: true), finding);
    }

    [Theory]
    [InlineData("zqx (00) 90000-0000", 4, 19)]
    [InlineData("zqx zqxabc@exemplo.invalid", 4, 26)]
    [InlineData("zqx zqxabc\uFF20exemplo.invalid", 4, 26)]
    [InlineData("zqx zqxabc\uFE6Bexemplo\uFF0Einvalid", 4, 26)]
    [InlineData("zqx zqxabc@exemplo.invalid...ok", 4, 26)]
    [InlineData("zqx zqxabc@exemplo.invalid2", 4, 27)]
    [InlineData("zqx zqxabc@exemplo.invalid.2 pessoas", 4, 26)]
    [InlineData("zqx zqxabc@exemplo.invalid.14h30", 4, 26)]
    [InlineData("zqx zqxabc@exemplo.invalid995\u00B21012", 4, 34)]
    public void PlantedContactBlocks(string text, int start, int end)
    {
        var finding = Assert.Single(Found(text));

        Assert.Equal(new ResidueFinding("itens.jsonl", 1, 3, Item, start, end, ResidueKind.Contact, Blocks: true), finding);
    }

    [Theory]
    [InlineData("oi Zqxana Qzvíla", 3, 16)]
    [InlineData("oi ZQXANA  QZVILA!", 3, 17)]
    [InlineData("oi zqxana.qzvila", 3, 16)]
    [InlineData("oi @zqxanaqzvila", 4, 16)]
    [InlineData("\U0001F602 zqx\u200Bana qzvi\u0301la", 2, 17)]
    [InlineData("oi ｚｑｘａｎａ qzvila", 3, 16)]
    [InlineData("oi zqx-ana qz.víla", 3, 18)]
    [InlineData("oi @zqxanaqzvila90", 4, 16)]
    [InlineData("oi zqxana qzvila2", 3, 16)]
    [InlineData("zqxanaPESSOA_12345678 qzvilaLUGAR_12345678", 0, 28)]
    [InlineData("z q x a n a q z v i l a", 0, 23)]
    [InlineData("zqx ana qzvila", 0, 14)]
    [InlineData("zqx\nana qzvi\r\n la", 0, 17)]
    public void NameOfTheMapBlocks(string text, int start, int end)
    {
        var finding = Assert.Single(Found(text, Named));

        Assert.Equal(new ResidueFinding("itens.jsonl", 1, 3, Item, start, end, ResidueKind.MapName, Blocks: true), finding);
    }

    [Theory]
    [InlineData("zqxana qzvilar")]
    [InlineData("zqxana")]
    [InlineData("zqx ana qzvi")]
    [InlineData("vruxo")]
    public void OnlyAWholeNameOfTheOwnConversationIsFound(string text) => Assert.Empty(Found(text, Named));

    [Theory]
    [InlineData("oi vru xo")]
    [InlineData("oi vru\nxo")]
    public void NameOfOneWordSplitByASpaceOnlyWarns(string text)
    {
        var report = Report(Named, File("itens.jsonl", JsonSerializer.Serialize(new { codigo = OtherItem, texto = text })));

        Assert.Equal((ResidueKind.SuspectedName, 3, 9), PlaceOf(Assert.Single(report.Findings)));
        Assert.False(report.Blocks);
    }

    [Fact]
    public void NameThatEndsInADigitSplitByASpaceOnlyWarns()
    {
        var names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = ["Zqx7"] };

        var finding = Assert.Single(Found("oi zqx 7", Nothing with { Names = names }));

        Assert.Equal((ResidueKind.SuspectedName, 3, 8, false), (finding.Kind, finding.Start, finding.End, finding.Blocks));
    }

    [Theory]
    [InlineData("oi zqx ana")]
    [InlineData("oi zqx-ana")]
    [InlineData("oi zqxana")]
    public void NameJoinedByAHyphenBlocksHoweverItIsSpaced(string text)
    {
        var names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = ["Zqx-Ana"] };

        var finding = Assert.Single(Found(text, Nothing with { Names = names }));

        Assert.Equal((ResidueKind.MapName, 3, text.Length, true), (finding.Kind, finding.Start, finding.End, finding.Blocks));
    }

    /// <summary>A name glued to an address, which the entrance did not mark in this message, stays whole after the cleaning, so that the map still finds it (#1646).</summary>
    [Theory]
    [InlineData("Zqx Zqw/zqx@exemplo.invalid", "Zqx Zqw")]
    [InlineData("zqx zqw|zqx@exemplo.invalid", "Zqx Zqw")]
    [InlineData("Zqx de Zqw=zqx@exemplo.invalid", "Zqx de Zqw")]
    [InlineData("Zqx Zqw Zqk\u2014zqx@exemplo.invalid", "Zqx Zqw Zqk")]
    public void NameGluedToAnAddressBlocksAfterTheCleaning(string raw, string name)
    {
        var boundaries = new TextBoundaries();
        var steps = new SanitizationSteps([new IdentifierStep(boundaries), new DestinationsStep()]);
        var left = Assert.IsType<SanitizedText>(new Sanitizer(steps, boundaries).Sanitize(raw, []).Sanitized).Text;

        var finding = Assert.Single(Found(left, Nothing with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [name] } }));

        Assert.Equal((ResidueKind.MapName, 0, name.Length), PlaceOf(finding));
        Assert.True(finding.Blocks);
        Assert.EndsWith("[contato]", left, StringComparison.Ordinal);
    }

    /// <summary>The words of a name are looked for across the end of a sentence too: the coincidence blocks, and leaves by the release of the stretch.</summary>
    [Fact]
    public void CoincidenceAcrossPunctuationBlocksUntilItIsReleased()
    {
        const string Text = "oi v. R uxo";
        var known = Nothing with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = ["Vr Uxo"] } };
        var release = new ReleasedStretch("itens.jsonl", 1, 3, 3, 11, ResidueKind.MapName, ReleasedStretch.DigestOf("v. R uxo"));

        var before = Assert.Single(Found(Text, known));
        var after = Assert.Single(Found(Text, known with { Released = [release] }));

        Assert.Equal((ResidueKind.MapName, 3, 11), PlaceOf(before));
        Assert.True(before.Blocks);
        Assert.Equal(before with { Blocks = false }, after);
    }

    [Fact]
    public void LongerSuspicionDoesNotHideTheNameItStartsWith()
    {
        var names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = ["Vruxo", "Vruxoqz"] };

        var finding = Assert.Single(Found("vruxo qz", Nothing with { Names = names }));

        Assert.Equal((ResidueKind.MapName, 0, 5), PlaceOf(finding));
    }

    [Theory]
    [InlineData("itens.jsonl")]
    [InlineData("ITENS.JSONL")]
    [InlineData("itens.Json")]
    public void NameWrittenWithAnEscapeOfJsonIsFound(string file)
    {
        var report = Report(Named, File(file, $$"""{"codigo":"{{Item}}","texto":"\u007aqxana\/Qzv\u00EDla"}"""));

        Assert.Equal((ResidueKind.MapName, 0, 13), PlaceOf(Assert.Single(report.Findings)));
    }

    /// <summary>With no names of the conversation there was no check, which is not the same as a conversation that has none.</summary>
    [Fact]
    public void RecordWhoseNamesDidNotComeBlocks()
    {
        var known = Nothing with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [Name], [OtherItem] = [] } };
        var file = File("itens.jsonl", $$"""
            {"codigo":"{{Item}}","texto":"zqx"}
            {"codigo":"{{OtherItem}}","texto":"zqx"}
            {"codigo":"ZQXSEMNOMESAQUI2","texto":"zqx vruxo"}
            {"codigo":null,"texto":"{{Name}}"}
            {"texto":"zqx"}
            """);

        var report = Report(known, file);

        Assert.Equal([new UncheckedRecord("itens.jsonl", 3), new UncheckedRecord("itens.jsonl", 4)], report.Unchecked);
        Assert.Equal((4, ResidueKind.MapName), (Assert.Single(report.Findings).Record, report.Findings[0].Kind));
        Assert.True(report.Blocks);
        Assert.True((report with { Findings = [] }).Blocks);
        Assert.False(Report(known, Items("zqx")).Blocks);
    }

    [Fact]
    public void RecordOfNoKnownConversationAnswersForEveryName()
    {
        var report = Report(Named, File("taxonomia.json", """{"exemplos":["zqx vruxo"]}"""));

        Assert.Equal((ResidueKind.MapName, 4, 9), PlaceOf(Assert.Single(report.Findings)));
    }

    [Fact]
    public void CodeBelowTheRootOfTheRecordNamesNoConversation()
    {
        var report = Report(Named, File("taxonomia.json", $$"""{"zqx":{"codigo":"{{Item}}"},"texto":"vruxo"}"""));

        Assert.Equal((ResidueKind.MapName, 0, 5), PlaceOf(Assert.Single(report.Findings)));
    }

    [Fact]
    public void LongestOfTheNamesThatStartTogetherIsTheOneFound()
    {
        var names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = ["Zqxana", Name, "z", "\u2764", "77"] };

        var findings = Found("zqxana qzvila z \u2764 77", Nothing with { Names = names });

        Assert.Equal((ResidueKind.MapName, 0, 13), PlaceOf(Assert.Single(findings)));
    }

    [Theory]
    [InlineData("foi em 12/03", ResidueKind.Date, 7, 12)]
    [InlineData("foi no natal", ResidueKind.Holiday, 7, 12)]
    [InlineData("foi em 2024", ResidueKind.Year, 7, 11)]
    public void WhatAnchorsInTheCalendarOnlyWarns(string text, ResidueKind kind, int start, int end)
    {
        var finding = Assert.Single(Found(text));

        Assert.Equal((kind, start, end), PlaceOf(finding));
        Assert.False(finding.Blocks);
    }

    [Fact]
    public void SuspicionOnlyWarns()
    {
        const string Text = "oi zqxuno e PESSOA_12345678 e [contato]";
        var suspected = new Dictionary<string, IReadOnlyList<Occurrence>> { [Text] = [Taken(3, 9), Taken(12, 27), Taken(12, 18), Taken(30, 39)] };

        var finding = Assert.Single(Found(Text, Nothing with { Suspected = suspected }));

        Assert.Equal(new ResidueFinding("itens.jsonl", 1, 3, Item, 3, 9, ResidueKind.SuspectedName, Blocks: false), finding);
    }

    [Fact]
    public void TextTheServiceDidNotAnswerForIsCounted()
    {
        var suspected = new Dictionary<string, IReadOnlyList<Occurrence>> { ["codigo"] = [], ["texto"] = [], ["zqx a"] = [] };

        var report = Report(Named with { Suspected = suspected }, Items("zqx a", "zqx b", "zqx c"));

        Assert.Equal(2, report.Unanswered);
    }

    [Fact]
    public void EveryFileIsSearched()
    {
        var files = Content.Select(name => File(name, $$"""{"zqx":["{{Document}}"]}""")).ToArray();

        var report = Report(Nothing, files);

        Assert.Equal(Content, report.Findings.Where(finding => finding.Blocks).Select(finding => finding.File));
    }

    [Fact]
    public void EveryRecordAndEveryTextOfItIsSearched()
    {
        var file = File("itens.jsonl", $$"""
            {"codigo":"{{Item}}","texto":"zqx"}
            {"{{Document}}":{"a":["zqx","{{Document}}"]},"b":{{Document.Replace(".", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal).Replace('0', '7')}},"codigo":"{{OtherItem}}"}
            """);

        var places = Report(Named, file).Findings.Select(finding => (finding.Record, finding.Part, finding.Code));

        Assert.Equal([(2, 0, OtherItem), (2, 3, OtherItem), (2, 5, OtherItem)], places);
    }

    [Theory]
    [InlineData("PESSOA_12345678 e LUGAR_12345678, ORGANIZACAO_12345678")]
    [InlineData("_PESSOA_12345678_ e @PESSOA_12345678_zqx")]
    [InlineData("[documento] [contato] [data] [dado]")]
    [InlineData("0a00000000000000000000000000000000000000000000000000000000000012")]
    [InlineData("2024-03-12T10:20:30.1234567Z")]
    [InlineData(Item)]
    public void WhatTheCoreItselfWritesIsNoResidue(string text) => Assert.Empty(Found(text, Named));

    [Fact]
    public void FractionOfAMeasureIsNoDocument() => Assert.Empty(Report(Nothing, File("medidas.json", """{"alfa":0.12345678901,"n":1234,"fim":null}""")).Findings);

    [Fact]
    public void ReleasedStretchStopsBlockingAndOnlyIt()
    {
        var files = Items($"zqx {Document} {Name}", $"zqx {Document}");
        var before = Report(Named, files).Findings;
        var release = new ReleasedStretch("itens.jsonl", 1, 3, 4, 18, ResidueKind.Document, ReleasedStretch.DigestOf(Document));

        var after = Report(Named with { Released = [release] }, files).Findings;

        Assert.Equal([true, true, true], before.Select(finding => finding.Blocks));
        Assert.Equal([before[0] with { Blocks = false }, before[1], before[2]], after);
    }

    [Fact]
    public void ReleaseOfAnotherTextInTheSamePlaceDoesNotStand()
    {
        var release = new ReleasedStretch("itens.jsonl", 1, 3, 4, 18, ResidueKind.Document, ReleasedStretch.DigestOf("000.000.000-02"));

        Assert.True(Assert.Single(Found($"zqx {Document}", Nothing with { Released = [release] })).Blocks);
    }

    [Fact]
    public void ReleaseDoesNotReachAnotherFile()
    {
        var files = new[] { "itens.jsonl", "fora.jsonl" }.Select(name => File(name, $$"""{"codigo":"{{Item}}","texto":"{{Document}}"}""")).ToArray();
        var release = new ReleasedStretch("itens.jsonl", 1, 3, 0, 14, ResidueKind.Document, ReleasedStretch.DigestOf(Document));

        var report = Report(Named with { Released = [release] }, files);

        Assert.Equal([("itens.jsonl", false), ("fora.jsonl", true)], report.Findings.Select(finding => (finding.File, finding.Blocks)));
        Assert.True(report.Blocks);
    }

    [Fact]
    public void ReleaseOutsideTheItemsReachesTheSameTextOutsideThemAndNeverInsideThem()
    {
        var files = new[] { "itens.jsonl", "fora.jsonl", "outro.jsonl" }.Select(name => File(name, $$"""{"codigo":"{{Item}}","texto":"{{Document}}"}""")).ToArray();
        var release = new ReleasedStretch("fora.jsonl", 1, 3, 0, 14, ResidueKind.Document, ReleasedStretch.DigestOf(Document));

        var report = Report(Named with { Released = [release] }, files);

        Assert.Equal([("itens.jsonl", true), ("fora.jsonl", false), ("outro.jsonl", false)], report.Findings.Select(finding => (finding.File, finding.Blocks)));
    }

    [Fact]
    public void ReleaseOutsideTheItemsDoesNotReachAnotherTextOutsideThem()
    {
        var files = new[] { "fora.jsonl", "outro.jsonl" }.Zip([Document, "000.000.000-02"], (name, text) => File(name, $$"""{"codigo":"{{Item}}","texto":"{{text}}"}""")).ToArray();
        var release = new ReleasedStretch("fora.jsonl", 1, 3, 0, 14, ResidueKind.Document, ReleasedStretch.DigestOf(Document));

        var report = Report(Named with { Released = [release] }, files);

        Assert.Equal([("fora.jsonl", false), ("outro.jsonl", true)], report.Findings.Select(finding => (finding.File, finding.Blocks)));
    }

    /// <summary>In the very place, and outside the items also in another one.</summary>
    [Theory]
    [InlineData("itens.jsonl", 1)]
    [InlineData("fora.jsonl", 1)]
    [InlineData("fora.jsonl", 9)]
    public void ReleaseOfOneKindLeavesTheOtherKindOfTheSameStretchBlocking(string name, int record)
    {
        const string Text = "zqx@exemplo.invalid";
        var file = File(name, $$"""{"codigo":"{{Item}}","texto":"{{Text}}"}""");
        var known = Nothing with { Names = new Dictionary<string, IReadOnlyCollection<string>> { [Item] = [Text] } };
        var release = new ReleasedStretch(name, record, 3, 0, 19, ResidueKind.Contact, ReleasedStretch.DigestOf(Text));

        var findings = Report(known with { Released = [release] }, file).Findings;

        Assert.Equal([(ResidueKind.Contact, false), (ResidueKind.MapName, true)], findings.Select(finding => (finding.Kind, finding.Blocks)).Order());
    }

    [Fact]
    public void ReleaseIsReadByCodePoints()
    {
        var release = new ReleasedStretch("itens.jsonl", 1, 3, 2, 16, ResidueKind.Document, ReleasedStretch.DigestOf(Document));

        Assert.False(Assert.Single(Found($"\U0001F602 {Document}", Nothing with { Released = [release] })).Blocks);
    }

    /// <summary>The items leave by their codes, whatever the order they are given in, and the record of a text is the line its item is written in.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecordLeadsToTheLineOfItsItem(bool isReversed)
    {
        var content = DatasetCase.Content with { Items = [.. isReversed ? DatasetCase.Content.Items.Reverse() : DatasetCase.Content.Items] };
        var file = DatasetWriter.Of(content).Single(one => one.Name == DatasetWriter.ItemsName);
        var codes = Encoding.UTF8.GetString(file.Content.Span).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonSerializer.Deserialize<JsonElement>(line).GetProperty("codigo").GetString()).ToList();

        var texts = AuditedTexts.Of(new AuditedFile(file.Name, file.Content));

        Assert.Equal(Enumerable.Range(1, codes.Count), texts.Select(text => text.Record).Distinct());
        Assert.All(texts, text => Assert.Equal(codes[text.Record - 1], text.Code));
    }

    [Fact]
    public void AddressGluedToADocumentIsFoundBesideIt()
    {
        var findings = Found($"a@b.invalid{Document}");

        Assert.Equal([(ResidueKind.Contact, 0, 11), (ResidueKind.Document, 11, 25)], findings.Select(PlaceOf));
    }

    [Fact]
    public void MarkerWithMoreDigitsIsNoMarker() =>
        Assert.Equal(ResidueKind.Document, Assert.Single(Found("PESSOA_00000000001")).Kind);

    /// <summary>
    /// The set as the core writes it, with codes, a seed and digests of the real length, has nothing that stops it but the model of the manifest, the measures of a campaign of three people included.
    /// The manifest is not written nor audited in production yet, and the decision 0110 says what is to be excused when it is.
    /// </summary>
    [Fact]
    public void OnlyTheModelOfTheManifestBlocksInWhatTheExportWritesOfItsOwn()
    {
        var codes = Enumerable.Range(0, 10).ToDictionary(at => CodeOf($"{at}"), _ => (IReadOnlyCollection<string>)[Name]);

        Assert.All([DatasetCase.Content, MeasuredCase.Content], content =>
        {
            var declared = content with { LegalBasis = DatasetSheet.DefaultLegalBasis };
            var files = DatasetWriter.Of(declared);
            DatasetFile[] written = [.. files, DatasetArchive.SumsOf(files), DatasetCase.ManifestOf(declared)];
            AuditedFile[] audited = [.. written.Select(file => File(file.Name, InRealForm(DatasetCase.TextOf(file))))];

            var report = Report(Nothing with { Names = codes }, audited);

            Assert.All(["medidas.json", "ficha.md", "sanitizacao.jsonl"], name => Assert.Contains(written, file => file.Name == name));
            Assert.Empty(report.Unchecked);
            var blocking = Assert.Single(report.Findings, finding => finding.Blocks);
            Assert.Equal(("manifesto.json", ResidueKind.Contact), (blocking.File, blocking.Kind));
            Assert.Equal(DatasetCase.Model, AuditedTexts.Of(audited.Single(file => file.Name == blocking.File))[blocking.Part].Text);
        });
    }

    [Theory]
    [InlineData("sanitizacao.jsonl")]
    [InlineData("itens.jsonl")]
    public void SyntheticSetIsKnownByItsBytesAndNotByItsName(string name)
    {
        var set = DatasetCase.TextOf(DatasetCase.Content, "sanitizacao.jsonl");

        Assert.Empty(Report(Nothing, File(name, set)).Findings);
        Assert.Contains(Report(Nothing, File(name, set[..^1] + " \n")).Findings, finding => finding.Blocks);
        Assert.Contains(Report(Nothing, File(name, set + "\n")).Findings, finding => finding.Blocks);
        Assert.Contains(Report(Nothing, File(name, $"{set}{{\"entrada\":\"{Document}\"}}\n")).Findings, finding => finding.Blocks);
        Assert.Contains(Report(Nothing, File(name, set[(set.IndexOf('\n', StringComparison.Ordinal) + 1)..])).Findings, finding => finding.Blocks);
    }

    [Fact]
    public void AnotherFileUnderTheNameOfTheSyntheticSetIsRead() =>
        Assert.True(Assert.Single(Report(Nothing, File("sanitizacao.jsonl", $"{{\"entrada\":\"{Document}\"}}\n")).Findings).Blocks);

    [Fact]
    public void LegalBasisIsReadInTheSheet() =>
        Assert.Contains(
            Report(Nothing, File("ficha.md", DatasetCase.TextOf(DatasetCase.Content with { LegalBasis = Document }, "ficha.md"))).Findings, finding => finding.Blocks);

    [Theory]
    [InlineData("itens.jsonl", "{\"texto\":\"Zqxana")]
    [InlineData("itens.jsonl", "Zqxana")]
    public void UnreadableFileIsRefusedWithoutQuotingIt(string name, string content)
    {
        var refusal = Assert.Throws<InvalidDataException>(() => Report(Nothing, File(name, content)));

        Assert.Contains(name, refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Zqx", refusal.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("ficha.md")]
    [InlineData("itens.jsonl")]
    public void BytesThatAreNotTextAreRefused(string name) =>
        Assert.Throws<InvalidDataException>(() => Report(Nothing, new AuditedFile(name, new byte[] { 0x22, 0xFF, 0x22 })));

    [Fact]
    public void NothingThatIsPrintedHoldsTheText()
    {
        var text = new AuditedText("itens.jsonl", 1, 3, Item, Name);
        var word = new ResidueWord(0, 6, Spaced: true, "zqxana");
        var release = new ReleasedStretch("itens.jsonl", 1, 3, 0, 14, ResidueKind.Document, ReleasedStretch.DigestOf(Document));
        var printed = $"{text} {word} {release} {Named} {Assert.Single(Found(Name, Named))}";

        Assert.DoesNotContain("zqxana", printed, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(release.Digest, printed, StringComparison.Ordinal);
    }

    /// <summary>The written file with a code of sixteen characters for each short one, and a seed and a digest of the chain of sixty-four.</summary>
    private static string InRealForm(string written) => Regex.Replace(written, "ZQ[XM]([0-9])", match => CodeOf(match.Groups[1].Value))
        .Replace(DatasetCase.Content.Campaign.Seed, ReleasedStretch.DigestOf("seed"), StringComparison.Ordinal)
        .Replace($"\"{DatasetCase.Delivery.ChainDigest}\"", $"\"{ReleasedStretch.DigestOf("chain")}\"", StringComparison.Ordinal);

    private static string CodeOf(string digit) => $"K7QM2XW9ABCD3FG{digit}";

    private static (ResidueKind Kind, int Start, int End) PlaceOf(ResidueFinding finding) => (finding.Kind, finding.Start, finding.End);

    private static Occurrence Taken(int start, int end) => new(start, end, OccurrenceKinds.Person, "PROPN", "nsubj");
}
