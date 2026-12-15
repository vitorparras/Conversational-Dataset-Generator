namespace Core.Host.Tests.Annotation;

/// <summary>The folder of each rehearsal taxonomy, so that a theory of the recording runs the same case once under each.</summary>
internal sealed class RehearsalFolders : TheoryData<string>
{
    internal const string First = "taxonomy";

    /// <summary>The same domain under other identifiers, another number of categories, whose order is not the alphabetical one, and other axes.</summary>
    internal const string Second = "taxonomy-second";

    public RehearsalFolders()
        : base(First, Second)
    {
    }
}
