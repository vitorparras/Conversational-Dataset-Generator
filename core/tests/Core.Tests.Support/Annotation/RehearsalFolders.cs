using Xunit;

namespace Core.Tests.Support.Annotation;

/// <summary>The folder of each rehearsal taxonomy, under the fixtures of the tests, so that a theory runs the same case once under each.</summary>
public sealed class RehearsalFolders : TheoryData<string>
{
    /// <summary>The taxonomy the worlds of the tests start with.</summary>
    public const string First = "taxonomy";

    /// <summary>The same domain under other identifiers, another number of categories, whose order is not the alphabetical one, and other axes.</summary>
    public const string Second = "taxonomy-second";

    /// <summary>Every folder, the one place that lists them.</summary>
    public static readonly IReadOnlyList<string> All = [First, Second];

    /// <summary>The theory over every folder.</summary>
    public RehearsalFolders()
        : base(All)
    {
    }
}
