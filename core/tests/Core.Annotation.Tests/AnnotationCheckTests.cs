namespace Core.Annotation.Tests;

/// <summary>
/// The judgment of an annotation against the version in force (#122): the label written in the order of the version, the principal chosen or derived by the tie from that order,
/// one value per axis, or "not decided" with a reason of the version; any other label refused naming its defect.
/// </summary>
public sealed class AnnotationCheckTests
{
    private static readonly Taxonomy Version = new(
        "ensaio-1",
        [Category("zqx-cat-a", "a"), Category("zqx-cat-a1", "b") with { Parent = "zqx-cat-a" }, Category("zqx-cat-b", "d")],
        [new DimensionAxis("zqx-eixo", "Eixo ZQX", [new("baixo", "Valor ZQX baixo"), new("alto", "Valor ZQX alto")])],
        [new("contexto-insuficiente", "Motivo ZQX do contexto"), new("fora-da-taxonomia", "Motivo ZQX de fora")]);

    private static readonly Dictionary<string, string> High = new(StringComparer.Ordinal) { ["zqx-eixo"] = "alto" };

    [Fact]
    public void TwoCategoriesWithAPrincipalAreWrittenInTheOrderOfTheVersion()
    {
        var verdict = AnnotationCheck.Judge(Version, new AnnotationRequest { Item = 1, Categories = ["zqx-cat-b", "zqx-cat-a"], Principals = ["zqx-cat-b"], Axes = High });

        Assert.Equal(("zqx-cat-a,zqx-cat-b", "zqx-cat-b", false, "zqx-eixo/alto", null), Shape(verdict));
    }

    [Fact]
    public void TieDerivesThePrincipalFromTheOrderOfTheVersion()
    {
        var verdict = AnnotationCheck.Judge(Version, new AnnotationRequest { Item = 1, Categories = ["zqx-cat-b", "zqx-cat-a1"], Tie = true, Axes = High });

        Assert.Equal(("zqx-cat-a1,zqx-cat-b", "zqx-cat-a1", true, "zqx-eixo/alto", null), Shape(verdict));
    }

    [Fact]
    public void UndecidedWithAReasonOfTheVersionHasNoLabel()
    {
        var verdict = AnnotationCheck.Judge(Version, new AnnotationRequest { Item = 1, Undecided = "fora-da-taxonomia" });

        Assert.Equal((string.Empty, null, null, string.Empty, "fora-da-taxonomia"), Shape(verdict));
    }

    [Fact]
    public void DomainWithoutAxesNeedsNoValue()
    {
        var verdict = AnnotationCheck.Judge(Version with { Axes = [] }, new AnnotationRequest { Item = 1, Categories = ["zqx-cat-a"], Principals = ["zqx-cat-a"] });

        Assert.Equal(("zqx-cat-a", "zqx-cat-a", false, string.Empty, null), Shape(verdict));
    }

    [Fact]
    public void EachDefectIsNamed()
    {
        AnnotationRequest decided = new() { Item = 1, Categories = ["zqx-cat-a", "zqx-cat-b"], Principals = ["zqx-cat-a"], Axes = High };
        AnnotationRequest[] requests =
        [
            decided with { Categories = ["zqx-cat-a", "zqx-cat-x"] },
            decided with { Categories = ["zqx-cat-a", "zqx-cat-a"] },
            decided with { Categories = [], Principals = [] },
            decided with { Principals = [] },
            decided with { Principals = ["zqx-cat-a", "zqx-cat-b"] },
            decided with { Principals = ["zqx-cat-a1"] },
            decided with { Tie = true },
            decided with { Categories = ["zqx-cat-a"], Principals = [], Tie = true },
            decided with { Axes = new Dictionary<string, string>(StringComparer.Ordinal) { ["zqx-eixo"] = "alto", ["zqx-outro"] = "alto" } },
            decided with { Axes = new Dictionary<string, string>(StringComparer.Ordinal) { ["zqx-eixo"] = "medio" } },
            decided with { Axes = new Dictionary<string, string>(StringComparer.Ordinal) },
            new AnnotationRequest { Item = 1, Undecided = "zqx-motivo" },
            decided with { Undecided = "contexto-insuficiente" },
            new AnnotationRequest { Item = 1, Undecided = "contexto-insuficiente", Tie = true },
            new AnnotationRequest { Item = 1, Undecided = "contexto-insuficiente", Principals = ["zqx-cat-a"] },
            new AnnotationRequest { Item = 1, Undecided = "contexto-insuficiente", Axes = High },
        ];

        Assert.Equal(
            [
                AnnotationDefect.UnknownCategory, AnnotationDefect.RepeatedCategory, AnnotationDefect.NoCategory, AnnotationDefect.PrincipalMissing,
                AnnotationDefect.MorePrincipals, AnnotationDefect.PrincipalOutside, AnnotationDefect.PrincipalWithTie, AnnotationDefect.TieWithOneCategory,
                AnnotationDefect.UnknownAxis, AnnotationDefect.ValueOutsideAxis, AnnotationDefect.AxisWithoutValue, AnnotationDefect.UnknownReason,
                AnnotationDefect.UndecidedWithLabels, AnnotationDefect.UndecidedWithLabels, AnnotationDefect.UndecidedWithLabels, AnnotationDefect.UndecidedWithLabels,
            ],
            requests.Select(request => AnnotationCheck.Judge(Version, request)).Select(verdict => verdict.Defect));
        Assert.All(requests, request => Assert.Null(AnnotationCheck.Judge(Version, request).Label));
    }

    [Theory]
    [InlineData("zqx-cat-a")]
    [InlineData("ZQX texto livre")]
    public void FirstIdentifierTheVersionDoesNotHaveIsNamed(string before)
    {
        var reason = AnnotationCheck.UnknownCategoryReason(Version, "zqx-dominio", new AnnotationRequest { Categories = [before, "zqx-cat-y", "zqx-cat-z"] });

        Assert.Equal("a categoria 'zqx-cat-y' não está na taxonomia em vigor do domínio 'zqx-dominio'; nada foi gravado", reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("zqx cat")]
    [InlineData("ZQX-cat")]
    [InlineData("-zqx-cat")]
    [InlineData("zqx-cat\n")]
    [InlineData("zqx-çat")]
    [InlineData("zqx-cat-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void UnknownCategoryThatIsNoIdentifierIsNotNamed(string? sent)
    {
        var request = new AnnotationRequest { Item = 1, Categories = [sent!], Principals = [sent!], Axes = High };

        var (defect, reason) = (AnnotationCheck.Judge(Version, request).Defect, AnnotationCheck.UnknownCategoryReason(Version, "zqx-dominio", request));

        Assert.Equal(AnnotationDefect.UnknownCategory, defect);
        Assert.Equal("uma categoria enviada não está na taxonomia em vigor do domínio 'zqx-dominio' e não tem a forma de um identificador; nada foi gravado", reason);
    }

    private static TaxonomyCategory Category(string id, string key) => new(id, "rótulo " + id, "definição " + id, [], [], key);

    // The lists joined by commas, so that the tuple compares them by content.
    private static (string, string?, bool?, string, string?) Shape(AnnotationVerdict verdict)
    {
        Assert.Null(verdict.Defect);
        var label = Assert.IsType<AnnotationLabel>(verdict.Label);
        return (string.Join(',', label.Categories), label.Principal, label.PrincipalDerived, string.Join(',', label.AxisValues), label.UndecidedReason);
    }
}
