namespace Core.Persistence.Content.Glossary;

/// <summary>How far the check of the example of an entry went in the material of the domain.</summary>
/// <param name="LastItem">The last item looked in; zero before the first.</param>
/// <param name="Checked">How many items were looked in.</param>
/// <param name="Total">How many items there were to look in, as last counted; zero before the first.</param>
/// <param name="Unopened">How many of the items looked in could not be opened to say.</param>
public sealed record GlossaryCheckProgress(long LastItem, int Checked, int Total, int Unopened)
{
    /// <summary>Whether the example was found, which ends the check.</summary>
    internal bool Found { get; init; }

    /// <summary>Whether no item was left to look in.</summary>
    internal bool IsWhole => Checked == Total;
}
