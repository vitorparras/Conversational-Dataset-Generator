namespace Core.Export.Writing;

/// <summary>Who annotated in the campaign, by the code they have in it.</summary>
public sealed record DatasetPerson(string Code, bool HasLeft);
