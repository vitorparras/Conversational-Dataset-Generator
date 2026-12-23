namespace Core.Persistence.Content.Campaigning;

/// <summary>What keeps a campaign from opening, one value per point.</summary>
public enum CampaignDefect
{
    /// <summary>Another campaign is open in the domain.</summary>
    AnotherOpen,

    /// <summary>No version of the taxonomy is in force in the domain.</summary>
    TaxonomyMissing,

    /// <summary>The form of the material was not chosen, or is none of the known ones.</summary>
    FormMissing,

    /// <summary>The form is the labelled sequence, which only opens with the marking of a span.</summary>
    LabeledSequence,

    /// <summary>The domain has no item of the form, accepted and with a text to read.</summary>
    NoItems,

    /// <summary>Nobody was chosen to annotate.</summary>
    PeopleMissing,

    /// <summary>Somebody chosen does not annotate in the domain.</summary>
    PersonNotAnnotating,

    /// <summary>Part of the items is read by two people, and fewer than two were chosen.</summary>
    PairNeedsTwoPeople,

    /// <summary>Fewer items than the share asks were left unread by two of the people chosen.</summary>
    TooFewToPair,

    /// <summary>The share read by two people is missing or is not from 0 to 100.</summary>
    PairPercent,

    /// <summary>The share that goes back to the same person is missing or is not from 0 to 100.</summary>
    RepeatPercent,

    /// <summary>The days until an item goes back are not from 1 to 365, or are missing where some go back.</summary>
    RepeatDays,

    /// <summary>Nothing counts as a divergence.</summary>
    DivergenceMissing,

    /// <summary>Whether the suggestion is shown was not said.</summary>
    SuggestionMissing,

    /// <summary>The suggestion is to be shown, and no mechanism of it is configured.</summary>
    SuggestionWithoutMechanism,

    /// <summary>When the campaign ends was not said.</summary>
    StopMissing,

    /// <summary>The campaign ends at a date, and the date is missing.</summary>
    StopDateMissing,

    /// <summary>The floor of agreement is missing or is not from 0 to 100 hundredths.</summary>
    Floor,

    /// <summary>The version of the taxonomy in force is not the one reviewed, or the database no longer takes it.</summary>
    TaxonomyChanged,

    /// <summary>The items of the form are not as many as were reviewed, or one of them can no longer be read.</summary>
    ItemsChanged,
}
