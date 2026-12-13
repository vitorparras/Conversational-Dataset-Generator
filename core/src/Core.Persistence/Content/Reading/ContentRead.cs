using Core.Persistence.Content.Sealing;

namespace Core.Persistence.Content.Reading;

/// <summary>A reading of one protected column of one row, by someone.</summary>
/// <param name="Actor">Who reads: the transaction declares them, and the event of the reading names them.</param>
/// <param name="Column">The protected column.</param>
/// <param name="DomainId">The domain whose row is read.</param>
/// <param name="RowId">The identifier of the row in the table of the column.</param>
public sealed record ContentRead(ContentActor Actor, ProtectedColumn Column, int DomainId, long RowId);
