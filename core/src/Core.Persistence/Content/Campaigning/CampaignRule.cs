namespace Core.Persistence.Content.Campaigning;

/// <summary>Says everything that keeps a declaration from opening a campaign, in the order the form asks it.</summary>
public static class CampaignRule
{
    private const int MostDays = 365;
    private const string LabeledSequenceForm = "labeled_sequence";

    /// <summary>The forms a campaign can be about, by their codes.</summary>
    public static IReadOnlyList<string> Forms => ["conversation", "comment", "document"];

    /// <summary>Every point missing or wrong in the declaration; none when the campaign can open.</summary>
    /// <param name="declared">What was declared.</param>
    /// <param name="ground">What the domain has now.</param>
    public static IReadOnlyList<CampaignDefect> DefectsOf(CampaignDeclaration declared, CampaignGround ground)
    {
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(ground);
        (bool Holds, CampaignDefect Defect)[] points =
        [
            (ground.AnotherOpen, CampaignDefect.AnotherOpen),
            (ground.Setting.TaxonomyVersion is null, CampaignDefect.TaxonomyMissing),
            (ground.Setting.TaxonomyVersion is { } version && declared.Reviewed is { } reviewed && reviewed.Version != version, CampaignDefect.TaxonomyChanged),
            .. OfMaterial(declared, ground),
            .. OfPeople(declared, ground),
            (!IsPercent(declared.PairPercent), CampaignDefect.PairPercent),
            (!IsPercent(declared.FloorPercent), CampaignDefect.Floor),
            (!IsPercent(declared.RepeatPercent), CampaignDefect.RepeatPercent),
            (!IsInterval(declared.RepeatDays, asked: declared.RepeatPercent is not 0), CampaignDefect.RepeatDays),
            (declared is { CountsCategories: false, CountsPrincipal: false, CountsAxes: false }, CampaignDefect.DivergenceMissing),
            (declared.Suggestion is null, CampaignDefect.SuggestionMissing),
            (declared.Suggestion is true && !ground.Setting.Suggests, CampaignDefect.SuggestionWithoutMechanism),
            (declared.Stop is null, CampaignDefect.StopMissing),
            (declared.Stop is CampaignStop.OnDate && declared.StopOn is null, CampaignDefect.StopDateMissing),
        ];
        return [.. points.Where(point => point.Holds).Select(point => point.Defect)];
    }

    private static IEnumerable<(bool Holds, CampaignDefect Defect)> OfMaterial(CampaignDeclaration declared, CampaignGround ground)
    {
        var (sequence, known) = (declared.Form is LabeledSequenceForm, declared.Form is { } form && Forms.Contains(form, StringComparer.Ordinal));
        return
        [
            (sequence, CampaignDefect.LabeledSequence),
            (!sequence && !known, CampaignDefect.FormMissing),
            (known && ground.Items == 0, CampaignDefect.NoItems),
            (known && ground.Items > 0 && declared.Reviewed is { } reviewed && reviewed.Items != ground.ItemsDigest, CampaignDefect.ItemsChanged),
        ];
    }

    private static IEnumerable<(bool Holds, CampaignDefect Defect)> OfPeople(CampaignDeclaration declared, CampaignGround ground)
    {
        var chosen = declared.People.Distinct().Count();
        return
        [
            (chosen == 0, CampaignDefect.PeopleMissing),
            (declared.People.Except(ground.Annotators.Select(person => person.Id)).Any(), CampaignDefect.PersonNotAnnotating),
            (chosen == 1 && declared.PairPercent > 0, CampaignDefect.PairNeedsTwoPeople),
            (chosen > 1 && ground.Items > 0 && IsPercent(declared.PairPercent) && declared.PairPercent > ground.LargestShare, CampaignDefect.TooFewToPair),
        ];
    }

    private static bool IsPercent(int? typed) => typed is >= 0 and <= 100;

    // Where nothing goes back the days may be left out or be zero; the ones typed are kept, so they are held to the year all the same.
    private static bool IsInterval(int? typed, bool asked) => typed is >= 1 and <= MostDays || (!asked && typed is null or 0);
}
