using Core.Boundary.Contracts;
using Core.Boundary.Text;

namespace Core.Boundary.Http;

/// <summary>
/// What refuses an answer for a whole item once its shape fits the contract: an occurrence in a text the item does not
/// have, or outside the text it names; a kind outside the closed list; a negative group; an author without exactly one
/// group; a group of more than one kind; two authors of distinct names in one group.
/// </summary>
internal static class ItemAnswerCheck
{
    /// <summary>The first problem, the occurrences before the groups, the authors before the kinds of the groups and the kinds before the names; null when every value fits the request.</summary>
    /// <param name="request">The request the answer is for; its texts are what the offsets are checked against.</param>
    /// <param name="response">The answer, already read as the contract declares it.</param>
    internal static ValidationProblem? FirstProblem(ItemAnalysisRequest request, ItemAnalysisResponse response) =>
        FirstOccurrenceProblem(request.Texts, response.Occurrences)
            ?? FirstKindProblem(response.Occurrences)
            ?? NegativeGroupProblem(response.Occurrences, response.AuthorGroups)
            ?? AuthorGroupProblem(request.Texts, response.AuthorGroups)
            ?? GroupKindProblem(response.Occurrences, response.AuthorGroups)
            ?? SharedAuthorGroupProblem(response.AuthorGroups);

    /// <summary>The length of each text in code points comes from the converter, never from counting here.</summary>
    private static ValidationProblem? FirstOccurrenceProblem(IEnumerable<ItemText> texts, IEnumerable<GroupedOccurrence> occurrences)
    {
        int[] lengths = [.. texts.Select(text => OffsetConverter.ToCodePointOffset(text.Text, text.Text.Length))];
        return occurrences
            .Select(occurrence => occurrence.TextIndex < 0 || occurrence.TextIndex >= lengths.Length
                ? ValidationProblem.TextOutsideItem
                : SpanProblem(occurrence, lengths[occurrence.TextIndex]))
            .FirstOrDefault(problem => problem is not null);
    }

    private static ValidationProblem? SpanProblem(GroupedOccurrence occurrence, int textLength)
    {
        if (occurrence.End < occurrence.Start)
        {
            return ValidationProblem.EndBeforeStart;
        }

        return occurrence.Start < 0 || occurrence.End > textLength ? ValidationProblem.OffsetOutsideText : null;
    }

    private static ValidationProblem? FirstKindProblem(IEnumerable<GroupedOccurrence> occurrences)
    {
        if (occurrences.Any(occurrence => !OccurrenceKinds.IsKnown(occurrence.Kind)))
        {
            return ValidationProblem.KindOutsideVocabulary;
        }

        return null;
    }

    private static ValidationProblem? NegativeGroupProblem(IEnumerable<GroupedOccurrence> occurrences, IEnumerable<AuthorGroup> authorGroups) =>
        occurrences.Select(occurrence => occurrence.Group).Concat(authorGroups.Select(group => group.Group)).Any(group => group < 0) ? ValidationProblem.NegativeGroup : null;

    /// <summary>One group for each distinct author named in the request, none missing, none repeated and none for a name it did not send.</summary>
    private static ValidationProblem? AuthorGroupProblem(IEnumerable<ItemText> texts, IReadOnlyCollection<AuthorGroup> groups)
    {
        var named = texts.Select(text => text.Author).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return groups.Count == named.Count && named.SetEquals(groups.Select(group => group.Author)) ? null : ValidationProblem.AuthorWithoutOneGroup;
    }

    /// <summary>One kind in each group, and a person in the group of an author: the marker goes by group, so a mixed group would mark a place as a person.</summary>
    private static ValidationProblem? GroupKindProblem(IEnumerable<GroupedOccurrence> occurrences, IEnumerable<AuthorGroup> authorGroups)
    {
        var ofAuthors = authorGroups.Select(group => group.Group).ToHashSet();
        var mixed = occurrences
            .GroupBy(occurrence => occurrence.Group)
            .Any(group => group.Select(occurrence => occurrence.Kind).Distinct(StringComparer.Ordinal).Count() > 1
                || (ofAuthors.Contains(group.Key) && group.Any(occurrence => !string.Equals(occurrence.Kind, OccurrenceKinds.Person, StringComparison.Ordinal))));
        return mixed ? ValidationProblem.GroupOfMoreThanOneKind : null;
    }

    /// <summary>Authors share a group only under one name, compared without case and accents as the core folds names (decision 0060): any other sharing would give two people one marker.</summary>
    private static ValidationProblem? SharedAuthorGroupProblem(IEnumerable<AuthorGroup> authorGroups)
    {
        var boundaries = new TextBoundaries();
        var shared = authorGroups
            .GroupBy(group => group.Group)
            .Any(group => group.Select(author => NameFolding.Folded(author.Author, boundaries).ToUpperInvariant()).Distinct(StringComparer.Ordinal).Count() > 1);
        return shared ? ValidationProblem.GroupOfMoreThanOneAuthor : null;
    }
}
