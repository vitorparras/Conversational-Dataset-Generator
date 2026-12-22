namespace Core.Agreement;

/// <summary>What the opinion on a campaign is given from. What could not be looked up is none, and never passes.</summary>
/// <param name="Closed">Whether the campaign is closed.</param>
/// <param name="Items">Every item of the campaign, the emptied among them.</param>
/// <param name="Measured">Whether the last measurement was made over the readings as they are.</param>
public sealed record ReadinessFacts(bool? Closed, IReadOnlyList<ReadinessItem>? Items, bool? Measured)
{
    /// <summary>What the progress tells of the campaign at the moment; none when it tells nothing.</summary>
    public ToldProgress? Told { get; init; }

    /// <summary>The items read more than once, as the progress tells them; none when it hides them.</summary>
    public long? ReadTwice { get; init; }
}
