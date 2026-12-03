namespace Core.Boundary.Http;

/// <summary>Why an answer of the language service was refused whole; it names the problem, never the text or an offset.</summary>
internal enum ValidationProblem
{
    /// <summary>The service declared a version of the contract the core does not know.</summary>
    UnknownContractVersion = 0,

    /// <summary>The body is not one well-formed JSON value in UTF-8: truncated, broken, or with a field repeated.</summary>
    MalformedJson = 1,

    /// <summary>The body has a field the contract does not declare, such as a confidence.</summary>
    UnknownField = 2,

    /// <summary>The body lacks a field the contract requires.</summary>
    MissingField = 3,

    /// <summary>A field holds a value of another type than the contract declares, or a null the contract does not allow.</summary>
    WrongValue = 4,

    /// <summary>An occurrence ends before it starts.</summary>
    EndBeforeStart = 5,

    /// <summary>An occurrence starts before the text or ends past it, counted in code points.</summary>
    OffsetOutsideText = 6,

    /// <summary>An occurrence has a kind outside the closed list of the contract.</summary>
    KindOutsideVocabulary = 7,

    /// <summary>An occurrence names a text the item does not have.</summary>
    TextOutsideItem = 8,

    /// <summary>An author of the item has no group, or more than one, or a group comes for a name the request did not carry.</summary>
    AuthorWithoutOneGroup = 9,

    /// <summary>A group joins occurrences of more than one kind, or the group of an author holds an occurrence that is not a person.</summary>
    GroupOfMoreThanOneKind = 10,

    /// <summary>An occurrence or an author has a group below zero.</summary>
    NegativeGroup = 11,

    /// <summary>Two authors share a group though their names differ beyond case and accents, as the core folds names (decision 0060).</summary>
    GroupOfMoreThanOneAuthor = 12,
}
