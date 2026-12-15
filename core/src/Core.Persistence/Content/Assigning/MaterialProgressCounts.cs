namespace Core.Persistence.Content.Assigning;

/// <summary>The counts the state of a material comes from, the items and the whole apart; the state itself is never stored.</summary>
/// <param name="Items">How many items the material has to annotate, the emptied ones aside.</param>
/// <param name="ItemsClosed">How many of them everyone they are assigned to decided.</param>
/// <param name="ItemDecisions">How many decisions were made on the items, each person counted once for each item.</param>
/// <param name="WholeDecisions">How many people decided the whole; none when the material is not annotated as a whole.</param>
public sealed record MaterialProgressCounts(int Items, int ItemsClosed, int ItemDecisions, int? WholeDecisions);
