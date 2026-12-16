namespace Core.Persistence.Content.Glossary;

/// <summary>What became of a doubt sent to be raised.</summary>
public enum GlossaryDoubtOutcome
{
    /// <summary>The doubt was raised and is open.</summary>
    Raised,

    /// <summary>The person does not annotate in the domain, and nothing was written.</summary>
    NotAnnotation,

    /// <summary>The item is not assigned to the person in the domain, and nothing was written.</summary>
    ItemNotFound,

    /// <summary>The text of the item is not the one the word was cut from any more, and nothing was written.</summary>
    TextChanged,

    /// <summary>Another write kept taking its place, and nothing was written.</summary>
    NotRaised,
}
