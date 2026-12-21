namespace Core.Persistence.Content.Assigning;

/// <summary>Who has what of a campaign, by code and without a name.</summary>
/// <param name="Campaign">The campaign.</param>
/// <param name="Number">Its number in the domain.</param>
/// <param name="Open">Whether it is open.</param>
public sealed record AssignmentBoard(long Campaign, int Number, bool Open)
{
    /// <summary>How many of its items still have their text.</summary>
    public int Items { get; init; }

    /// <summary>How many of these were drawn for two people.</summary>
    public int Pairs { get; init; }

    /// <summary>What each code has, by code.</summary>
    public IReadOnlyList<AssignmentShare> Shares { get; init; } = [];

    /// <summary>The draws of the campaign, the one of the opening first.</summary>
    public IReadOnlyList<AssignmentDraw> Draws { get; init; } = [];

    /// <summary>How many readings a new draw would give to each code that receives any, by code; none with the campaign closed.</summary>
    public IReadOnlyList<KeyValuePair<string, int>> Receives { get; init; } = [];

    /// <summary>How many readings were left by who no longer covers them.</summary>
    public int Left => Shares.Sum(share => share.Left);

    /// <summary>How many of the readings left nobody can receive, since who still annotates has the item or already read it.</summary>
    public int Unplaced => Left - Receives.Sum(received => received.Value);
}
