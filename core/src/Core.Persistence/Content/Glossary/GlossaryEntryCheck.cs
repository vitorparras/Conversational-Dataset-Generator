namespace Core.Persistence.Content.Glossary;

/// <summary>What the check of the example of an entry says of it so far.</summary>
/// <param name="State">Whether the entry holds.</param>
/// <param name="Checked">How many items were looked in.</param>
/// <param name="Total">How many items there were to look in, as last counted; zero while the check did not begin.</param>
/// <param name="Unopened">How many of them could not be opened to say, which is why the entry was refused when it is more than zero.</param>
public sealed record GlossaryEntryCheck(GlossaryEntryState State, int Checked, int Total, int Unopened)
{
    /// <summary>Whether the entry was refused because its example occurs in the material.</summary>
    public bool FoundTheExample => State == GlossaryEntryState.Refused && Unopened == 0;
}
