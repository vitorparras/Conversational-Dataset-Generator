using System.Text;
using System.Text.Json;
using Core.Boundary.Contracts;
using Core.Boundary.Text;
using Core.Export.Auditing;
using Core.Ingestion.Contracts.Residue;
using Core.Ingestion.Sanitizing;
using Core.Ingestion.Tests.Sanitizing;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Auditing;

/// <summary>An identifier split by an invisible character, an odd separator or another script blocks the export, whatever is written around it.</summary>
public sealed class ResidueAuditTests
{
    [Fact]
    [Trait("Kind", "Property")]
    public void BrokenIdentifierIsFound()
    {
        var around = SignalTexts.Of([.. SignalTexts.Kinds]).Select(sample => sample.Text);

        PropertyRunner.FromProcess().Check(Gen.Select(around, SyntheticIdentifiers.Variants(split: true), around), generated =>
        {
            var (before, planted, after) = generated;
            var boundaries = new TextBoundaries();
            var lead = $"{before} zqx ";
            var line = JsonSerializer.Serialize(new { texto = $"{lead}{planted.Written} zqx {after}" });
            var nothing = new AuditKnowledge(new Dictionary<string, IReadOnlyCollection<string>>(), new Dictionary<string, IReadOnlyList<Occurrence>>(), []);

            var report = new ResidueAudit(new ResidueForms(boundaries), boundaries).Find([new AuditedFile("itens.jsonl", Encoding.UTF8.GetBytes(line))], nothing);

            var (from, until) = (boundaries.CodePointCount(lead), boundaries.CodePointCount(lead + planted.Written));
            Assert.Contains(report.Findings, finding => finding.Blocks && finding.Kind is ResidueKind.Document or ResidueKind.Contact && finding.Start < until && finding.End > from);
        });
    }
}
