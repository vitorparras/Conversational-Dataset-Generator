namespace Core.Persistence.Content.Exporting;

/// <summary>The rule of what leaves, as the application composes it.</summary>
/// <param name="facts">What is recorded of the campaign at the moment the rest is read.</param>
/// <returns>What leaves; none when nothing may, and then nothing more is read.</returns>
public delegate ExportChoice? ExportChoosing(ExportFacts facts);
