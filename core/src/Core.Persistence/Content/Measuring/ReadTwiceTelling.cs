namespace Core.Persistence.Content.Measuring;

/// <summary>What the progress tells of the items read more than once, brought by who composes the application, so that the rule of the screen is written once.</summary>
/// <param name="twice">How many items of the campaign more than one person read, as last published.</param>
/// <param name="items">How many items the campaign has, as last published.</param>
/// <param name="measured">How many items each measurement kept of the campaign measured.</param>
/// <param name="limit">The limit of the small slice of the domain.</param>
/// <returns>The count shown; none when it is hidden.</returns>
public delegate long? ReadTwiceTelling(long twice, long items, IReadOnlyList<long> measured, int limit);
