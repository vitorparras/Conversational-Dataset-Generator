using Core.Annotation;
using Core.Host.Tests.Privacy;
using Core.Host.Tests.Submissions;

namespace Core.Host.Tests.Annotation;

/// <summary>The rehearsal taxonomy a case runs under: the case names a category, an axis or a reason by its place in the file, and so depends on no identifier.</summary>
internal sealed class RehearsalTaxonomy
{
    private readonly Taxonomy taxonomy;

    internal RehearsalTaxonomy(string folder)
    {
        Folder = Path.Combine(RepositoryFiles.Root(), "core", "tests", "fixtures", folder);
        var file = Path.Combine(Folder, SubmissionWorld.NameOf(SubmissionWorld.Domain) + ".json");
        taxonomy = TaxonomyFile.Read(File.ReadAllBytes(file)).Taxonomy ?? throw new InvalidOperationException($"{file} is no taxonomy.");
    }

    /// <summary>The folder the start reads the taxonomy from.</summary>
    internal string Folder { get; }

    internal string Version => taxonomy.Version;

    internal IEnumerable<string> Categories => taxonomy.Categories.Select(category => category.Id);

    internal string First => taxonomy.Categories[0].Id;

    /// <summary>The subcategory, declared after the first and before the last.</summary>
    internal string Child => taxonomy.Categories.Single(category => category.Parent is not null).Id;

    internal string Last => taxonomy.Categories[^1].Id;

    internal string Axis => taxonomy.Axes[0].Id;

    internal string Reason => taxonomy.UndecidedReasons[^1];

    /// <summary>The member of the request that gives every axis its last value.</summary>
    internal string Axes => "\"axes\":{" + string.Join(',', taxonomy.Axes.Select(axis => $"\"{axis.Id}\":\"{axis.Values[^1]}\"")) + "}";

    /// <summary>What the column of the axes keeps of <see cref="Axes"/>, with the lines joined by commas.</summary>
    internal string AxisValues => string.Join(',', taxonomy.Axes.Select(axis => axis.Id + "/" + axis.Values[^1]));

    /// <summary>A whole label of the categories given, the first of them the principal.</summary>
    internal string Label(params string[] categories) =>
        $$"""{"categories":["{{string.Join("\",\"", categories)}}"],"principals":["{{categories[0]}}"],{{Axes}}}""";
}
