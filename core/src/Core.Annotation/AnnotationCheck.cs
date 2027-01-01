namespace Core.Annotation;

/// <summary>
/// Judges an annotation against the version of the taxonomy in force (decisions 0016, 0022 and 0083): the categories have no order of their own, so they are written in the order
/// of the version, and a tie derives the principal as the first of them in that order, written as a value bound to the version. One value per axis of the version. The database
/// holds the same rules for a label that comes by any other way; this names the defect to who sent it.
/// </summary>
public static class AnnotationCheck
{
    /// <summary>What is wrong with the target: exactly one of an item and a conversation, and spans, none of them null, only of an item; none when it is right.</summary>
    /// <param name="request">What who annotates sent.</param>
    public static AnnotationDefect? TargetDefect(AnnotationRequest request)
    {
        var one = request.Item is null != request.Conversation is null;
        var placed = request.Spans is null || (request.Item is not null && request.Spans.All(span => span is not null));
        return one && placed ? null : AnnotationDefect.TargetUnclear;
    }

    /// <summary>The label to write, or the first defect found.</summary>
    /// <param name="version">The taxonomy in force for the domain of the session.</param>
    /// <param name="request">What who annotates sent.</param>
    public static AnnotationVerdict Judge(Taxonomy version, AnnotationRequest request)
    {
        if (request.Undecided is { } reason)
        {
            if (request.Categories.Count > 0 || request.Principals.Count > 0 || request.Tie || request.Axes.Count > 0)
            {
                return Refused(AnnotationDefect.UndecidedWithLabels);
            }

            return version.UndecidedReasons.Any(one => one.Id == reason)
                ? new AnnotationVerdict(new AnnotationLabel([], null, null, [], reason), null)
                : Refused(AnnotationDefect.UnknownReason);
        }

        var order = version.Categories.Select(category => category.Id).ToList();
        if (CategoryDefect(order, request.Categories) is { } wrong)
        {
            return Refused(wrong);
        }

        List<string> categories = [.. request.Categories.OrderBy(order.IndexOf)];
        if (PrincipalDefect(request, categories) is { } misplaced)
        {
            return Refused(misplaced);
        }

        if (AxisDefect(version.Axes, request.Axes) is { } unvalued)
        {
            return Refused(unvalued);
        }

        var principal = request.Tie ? categories[0] : request.Principals[0];
        List<string> values = [.. version.Axes.Select(axis => axis.Id + "/" + request.Axes[axis.Id])];
        return new AnnotationVerdict(new AnnotationLabel(categories, principal, request.Tie, values, null), null);
    }

    /// <summary>
    /// Why a category the version does not have is refused, to who sent it: names the domain and the first such category, or only the domain when none has the form of an identifier,
    /// since it may then be any text. It never says whether another domain has the category: that would tell its taxonomy to who has no access to it.
    /// </summary>
    /// <param name="version">The taxonomy in force for the domain of the session.</param>
    /// <param name="domain">The name of that domain.</param>
    /// <param name="request">What who annotates sent.</param>
    public static string UnknownCategoryReason(Taxonomy version, string domain, AnnotationRequest request) =>
        request.Categories.Concat((request.Spans ?? []).SelectMany(span => span.Categories)).FirstOrDefault(category => TaxonomyCoherence.HasIdForm(category) && version.Categories.All(known => known.Id != category)) is { } unknown
            ? $"a categoria '{unknown}' não está na taxonomia em vigor do domínio '{domain}'; nada foi gravado"
            : $"uma categoria enviada não está na taxonomia em vigor do domínio '{domain}' e não tem a forma de um identificador; nada foi gravado";

    private static AnnotationVerdict Refused(AnnotationDefect defect) => new(null, defect);

    private static AnnotationDefect? CategoryDefect(List<string> order, IReadOnlyList<string> categories)
    {
        if (categories.Count == 0)
        {
            return AnnotationDefect.NoCategory;
        }

        if (categories.Any(category => !order.Contains(category, StringComparer.Ordinal)))
        {
            return AnnotationDefect.UnknownCategory;
        }

        return categories.Distinct(StringComparer.Ordinal).Count() < categories.Count ? AnnotationDefect.RepeatedCategory : null;
    }

    private static AnnotationDefect? PrincipalDefect(AnnotationRequest request, List<string> categories) => (request.Tie, request.Principals.Count) switch
    {
        (true, > 0) => AnnotationDefect.PrincipalWithTie,
        (true, _) when categories.Count < 2 => AnnotationDefect.TieWithOneCategory,
        (true, _) => null,
        (false, 0) => AnnotationDefect.PrincipalMissing,
        (false, > 1) => AnnotationDefect.MorePrincipals,
        _ when !categories.Contains(request.Principals[0], StringComparer.Ordinal) => AnnotationDefect.PrincipalOutside,
        _ => null,
    };

    private static AnnotationDefect? AxisDefect(IReadOnlyList<DimensionAxis> axes, IReadOnlyDictionary<string, string> values)
    {
        foreach (var (axis, value) in values)
        {
            var declared = axes.FirstOrDefault(one => one.Id == axis);
            if (declared is null)
            {
                return AnnotationDefect.UnknownAxis;
            }

            if (declared.Values.All(one => one.Id != value))
            {
                return AnnotationDefect.ValueOutsideAxis;
            }
        }

        return axes.All(axis => values.ContainsKey(axis.Id)) ? null : AnnotationDefect.AxisWithoutValue;
    }
}
