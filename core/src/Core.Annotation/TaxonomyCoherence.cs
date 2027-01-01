namespace Core.Annotation;

/// <summary>
/// What a taxonomy read from its file must hold to be loaded: identifiers of a closed form, none repeated; a parent declared before its child, so no category descends from itself;
/// one key per category, of one character, neither repeated nor one the screen of the annotation keeps for itself; every axis with values; a label for each category, axis, value and reason, not repeated among the values of one axis nor among the reasons; at least one category and one reason; no category with two changes declared, nor a change of two kinds.
/// An empty list of axes is a domain with no dimension, and is accepted.
/// </summary>
internal static class TaxonomyCoherence
{
    /// <summary>The keys the screen of the annotation keeps: the blocks before and after, the tie of the principal, the glossary and the criteria.</summary>
    private static string ReservedKeys => "[]egc";

    internal static List<string> DefectsOf(Taxonomy taxonomy)
    {
        if (HasNull(taxonomy))
        {
            return ["null no lugar de uma categoria, de um eixo ou de um item de lista"];
        }

        var defects = new List<string>();
        if (!HasIdForm(taxonomy.Version))
        {
            defects.Add($"versão '{taxonomy.Version}' fora da forma {IdForm}");
        }

        CategoryDefects(taxonomy.Categories, defects);
        AxisDefects(taxonomy.Axes, defects);
        OptionDefects("motivo de não decidir", taxonomy.UndecidedReasons, defects);
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var change in taxonomy.Changes ?? [])
        {
            IdDefects("mudança da categoria", change.Category, changed, defects);
            if (!Enum.IsDefined(change.Kind))
            {
                defects.Add($"mudança da categoria '{change.Category}' com mais de um tipo em \"kind\"; declare um só");
            }
        }

        return defects;
    }

    /// <summary>The reader refuses a null property but not a null item of a list, which no rule below expects.</summary>
    private static bool HasNull(Taxonomy taxonomy) =>
        taxonomy.Categories.Any(category => category is null || category.Includes.Any(text => text is null) || category.Excludes.Any(text => text is null))
        || taxonomy.Axes.Any(axis => axis is null || axis.Values.Any(value => value is null))
        || taxonomy.UndecidedReasons.Any(reason => reason is null)
        || taxonomy.Changes?.Any(change => change is null) == true;

    /// <summary>The closed form of an identifier, as the defects name it.</summary>
    private const string IdForm = "^[a-z0-9][a-z0-9._-]{0,63}$";

    /// <summary>A lowercase ASCII letter or digit first, then up to 63 of those or '.', '_' and '-'.</summary>
    internal static bool HasIdForm(string? id) =>
        id is { Length: > 0 and <= 64 } && IsLetterOrDigit(id[0]) && id.All(one => IsLetterOrDigit(one) || one is '.' or '_' or '-');

    private static bool IsLetterOrDigit(char one) => char.IsAsciiLetterLower(one) || char.IsAsciiDigit(one);

    private static void CategoryDefects(IReadOnlyList<TaxonomyCategory> categories, List<string> defects)
    {
        if (categories.Count == 0)
        {
            defects.Add("nenhuma categoria declarada");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var category in categories)
        {
            IdDefects("categoria", category.Id, ids, defects);
            if (string.IsNullOrWhiteSpace(category.Label) || string.IsNullOrWhiteSpace(category.Definition))
            {
                defects.Add($"categoria '{category.Id}' sem rótulo ou sem definição");
            }

            if (category.Parent is { } parent && (parent == category.Id || !ids.Contains(parent)))
            {
                defects.Add($"categoria '{category.Id}' com pai '{parent}' que não foi declarado antes dela");
            }

            KeyDefects(category, keys, defects);
        }
    }

    private static void KeyDefects(TaxonomyCategory category, HashSet<string> keys, List<string> defects)
    {
        if (category.Key.Length != 1 || string.IsNullOrWhiteSpace(category.Key))
        {
            defects.Add($"categoria '{category.Id}' com tecla '{category.Key}', que não é um caractere");
        }
        else if (ReservedKeys.Contains(category.Key, StringComparison.Ordinal))
        {
            defects.Add($"categoria '{category.Id}' com a tecla reservada '{category.Key}'");
        }
        else if (!keys.Add(category.Key))
        {
            defects.Add($"tecla repetida: '{category.Key}', na categoria '{category.Id}'");
        }
    }

    private static void AxisDefects(IReadOnlyList<DimensionAxis> axes, List<string> defects)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var axis in axes)
        {
            IdDefects("eixo", axis.Id, ids, defects);
            LabelDefects("eixo", axis.Id, axis.Label, [], defects);
            OptionDefects($"valor do eixo '{axis.Id}'", axis.Values, defects);
        }
    }

    private static void OptionDefects(string what, IReadOnlyList<TaxonomyOption> options, List<string> defects)
    {
        if (options.Count == 0)
        {
            defects.Add($"nenhum {what} declarado");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var option in options)
        {
            IdDefects(what, option.Id, ids, defects);
            LabelDefects(what, option.Id, option.Label, labels, defects);
        }
    }

    private static void LabelDefects(string what, string id, string label, HashSet<string> seen, List<string> defects)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            defects.Add($"{what} '{id}' sem rótulo");
        }
        else if (!seen.Add(label.Trim()))
        {
            defects.Add($"rótulo de {what} repetido: '{label}', em '{id}'");
        }
    }

    private static void IdDefects(string what, string id, HashSet<string> seen, List<string> defects)
    {
        if (!HasIdForm(id))
        {
            defects.Add($"{what} '{id}' fora da forma {IdForm}");
        }
        else if (!seen.Add(id))
        {
            defects.Add($"identificador de {what} repetido: '{id}'");
        }
    }
}
