using Core.Boundary.Contracts;
using Core.Export.Auditing;
using Core.Export.Writing;

namespace Core.Host.Releasing;

/// <summary>Looks for residue in the files of a set as they would leave.</summary>
internal static class ReleaseAudit
{
    /// <summary>What the audit says of the files, without what only the language service would suspect, which stops nothing.</summary>
    /// <param name="files">The files, already written.</param>
    /// <param name="names">What the reversal maps say was in the texts, by the code of each item.</param>
    internal static ResidueReport Of(IEnumerable<DatasetFile> files, IReadOnlyDictionary<string, IReadOnlyCollection<string>> names) => CompositionRoot.ResidueAuditOf().Find(
        [.. files.Select(file => new AuditedFile(file.Name, file.Content))], new AuditKnowledge(names, new Dictionary<string, IReadOnlyList<Occurrence>>(), []));
}
