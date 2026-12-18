using Core.Annotation;
using Core.Persistence.Content;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// A rehearsal taxonomy as the version the database keeps of it, read from the file beside the tests: a case names a label by its place in the file, and so depends on no identifier.
/// </summary>
internal sealed class RehearsalVersion
{
    internal RehearsalVersion(string folder)
    {
        var file = Path.Combine(AppContext.BaseDirectory, folder, "zqx-domain-a.json");
        Taxonomy = TaxonomyFile.Read(File.ReadAllBytes(file)).Taxonomy ?? throw new InvalidOperationException($"{file} is no taxonomy.");
    }

    /// <summary>The taxonomy as the file declares it.</summary>
    internal Taxonomy Taxonomy { get; }

    internal string Version => Taxonomy.Version;

    internal string First => Taxonomy.Categories[0].Id;

    internal string Last => Taxonomy.Categories[^1].Id;

    internal string Axis => Taxonomy.Axes[0].Id;

    /// <summary>A value of the first axis that is not its last, so that it and <see cref="Axes"/> give the axis two.</summary>
    internal string OtherValue => Axis + "/" + Taxonomy.Axes[0].Values[0].Id;

    /// <summary>Every axis at its last value, one per line.</summary>
    internal string Axes => string.Join('\n', Taxonomy.Axes.Select(axis => axis.Id + "/" + axis.Values[^1].Id));

    /// <summary>The version in the domain, each category as its identifier or after its parent, each value after its axis, one per line, as the start writes it.</summary>
    internal TaxonomyVersionRow Row(int domainId) =>
        new(
            domainId,
            $"zqx-dominio-{domainId}",
            Version,
            new string('a', 64),
            string.Join('\n', Taxonomy.Categories.Select(category => category.Parent is { } parent ? parent + "/" + category.Id : category.Id)),
            string.Join('\n', Taxonomy.Axes.SelectMany(axis => axis.Values.Select(value => axis.Id + "/" + value.Id))),
            string.Join('\n', Taxonomy.UndecidedReasons.Select(reason => reason.Id)));
}
