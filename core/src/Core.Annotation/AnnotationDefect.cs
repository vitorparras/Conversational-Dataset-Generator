namespace Core.Annotation;

/// <summary>What is wrong with an annotation, each named on its own.</summary>
public enum AnnotationDefect
{
    /// <summary>A category the version does not have.</summary>
    UnknownCategory = 0,

    /// <summary>A category sent twice.</summary>
    RepeatedCategory = 1,

    /// <summary>No category, and not "not decided".</summary>
    NoCategory = 2,

    /// <summary>No principal and no tie.</summary>
    PrincipalMissing = 3,

    /// <summary>More than one principal.</summary>
    MorePrincipals = 4,

    /// <summary>A principal that is not one of the categories.</summary>
    PrincipalOutside = 5,

    /// <summary>A principal sent with the tie, which derives it.</summary>
    PrincipalWithTie = 6,

    /// <summary>A tie with a single category, among which there is nothing to tie.</summary>
    TieWithOneCategory = 7,

    /// <summary>An axis the version does not have.</summary>
    UnknownAxis = 8,

    /// <summary>A value its axis does not have.</summary>
    ValueOutsideAxis = 9,

    /// <summary>An axis of the version with no value.</summary>
    AxisWithoutValue = 10,

    /// <summary>A reason for not deciding the version does not have.</summary>
    UnknownReason = 11,

    /// <summary>"Not decided" with a category, a principal, the tie or a value.</summary>
    UndecidedWithLabels = 12,

    /// <summary>A load of the form unknown, expired, of another person or of another target: what it served cannot be told, so nothing is written.</summary>
    LoadRefused = 13,

    /// <summary>No target, an item and a conversation together, or spans with no item.</summary>
    TargetUnclear = 14,

    /// <summary>A span of an item whose form is not annotated by span.</summary>
    SpanNotAdmitted = 15,

    /// <summary>A limit of the span before the beginning or after the end of the text.</summary>
    SpanOutside = 16,

    /// <summary>A span that ends where it begins, or before.</summary>
    SpanInverted = 17,

    /// <summary>A limit of the span between the two halves of one character.</summary>
    SpanInsidePair = 18,

    /// <summary>The text of the item changed, or stopped being readable, after the form was opened: the limits may point to other words, so nothing is written.</summary>
    TextChanged = 19,

    /// <summary>Support sent where no unit of the text is offered to be marked: the annotation is recorded there with the whole as its support.</summary>
    SupportNotAdmitted = 20,

    /// <summary>The annotation of an item of a form annotated only by span, sent without its list of spans.</summary>
    SpanMissing = 21,

    /// <summary>The same limits twice among the spans of a reading.</summary>
    SpanRepeated = 22,

    /// <summary>A correction sent with spans: only the annotation of a whole is corrected.</summary>
    SpanCorrected = 23,

    /// <summary>A category, a principal, the tie or a value sent beside the spans, and not inside one.</summary>
    LabelOutsideSpans = 24,

    /// <summary>More spans than a reading holds.</summary>
    TooManySpans = 25,
}
