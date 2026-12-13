namespace Core.Persistence.People;

/// <summary>A notice of a person that was not yet read, as the list shows it; the grant only for the notice of a grant that ends.</summary>
public sealed record PersonNotice(long Id, NoticeCode Code, int? SessionsEnded, DateTimeOffset CreatedAt, EndingGrant? Grant = null);
