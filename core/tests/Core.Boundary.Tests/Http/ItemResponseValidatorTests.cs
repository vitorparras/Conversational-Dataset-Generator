using System.Text;
using Core.Boundary.Contracts;
using Core.Boundary.Http;

namespace Core.Boundary.Tests.Http;

/// <summary>
/// An answer for a whole item is used only when every occurrence names a text of the item and falls inside that text,
/// every author named in the request has exactly one group, no group is negative, every group is of one kind, and authors share a group only under
/// one name; one problem refuses the whole answer.
/// </summary>
public sealed class ItemResponseValidatorTests
{
    /// <summary>The three texts of the request fixture measure 21, 28 and 15 code points.</summary>
    private static readonly ItemAnalysisRequest Request = ContractFixture.ReadItemRequest("accepted/item-request.json");

    private const string BothAuthors = /*lang=json,strict*/ """[{"author":"ZQX-AUTOR-A","group":7},{"author":"ZQX-AUTOR-B","group":8}]""";

    [Fact]
    public void EveryOccurrenceInsideItsTextIsAcceptedWhole()
    {
        var validation = Validate(Encoding.UTF8.GetBytes(ContractFixture.Text("accepted/item-response.json")));

        Assert.Equal(ContractFixture.ReadItemResponse("accepted/item-response.json").Occurrences, validation.Response?.Occurrences);
    }

    [Theory]
    [InlineData(0, 0, 21)]
    [InlineData(1, 28, 28)]
    [InlineData(2, 0, 15)]
    public void OccurrenceUpToTheEndOfItsOwnTextIsAccepted(int textIndex, int start, int end)
    {
        var validation = Validate(WithOccurrence(textIndex, start, end));

        Assert.Equal(new GroupedOccurrence(textIndex, start, end, "PERSON", "PROPN", "obl", 7), Assert.Single(validation.Response!.Occurrences));
    }

    [Theory]
    [InlineData(-1, 0, 1, nameof(ValidationProblem.TextOutsideItem))]
    [InlineData(3, 0, 1, nameof(ValidationProblem.TextOutsideItem))]
    [InlineData(0, 2, 28, nameof(ValidationProblem.OffsetOutsideText))]
    [InlineData(0, 0, 22, nameof(ValidationProblem.OffsetOutsideText))]
    [InlineData(1, 0, 29, nameof(ValidationProblem.OffsetOutsideText))]
    [InlineData(2, 0, 16, nameof(ValidationProblem.OffsetOutsideText))]
    [InlineData(1, -1, 3, nameof(ValidationProblem.OffsetOutsideText))]
    [InlineData(1, 5, 4, nameof(ValidationProblem.EndBeforeStart))]
    public void OccurrenceOutsideItsTextIsRefused(int textIndex, int start, int end, string expected)
    {
        var validation = Validate(WithOccurrence(textIndex, start, end));

        Assert.Equal((null, expected), (validation.Response, validation.Problem?.ToString()));
    }

    [Fact]
    public void OccurrenceWithoutGroupIsRefusedByTheNewContract()
    {
        var body = $$"""
            {"occurrences":[{"text_index":0,"start":2,"end":10,"kind":"PERSON","part_of_speech":"PROPN","syntactic_role":"nsubj"}],
             "author_groups":{{BothAuthors}},"model_version":null}
            """;

        var validation = Validate(Encoding.UTF8.GetBytes(body));

        Assert.Equal((null, ValidationProblem.MissingField), (validation.Response, validation.Problem));
    }

    [Theory]
    [InlineData("", nameof(ValidationProblem.MissingField))]
    [InlineData(""","author_groups":[{"author":"ZQX-AUTOR-A"},{"author":"ZQX-AUTOR-B","group":1}]""", nameof(ValidationProblem.MissingField))]
    [InlineData(""","author_groups":[{"author":"ZQX-AUTOR-A","group":null},{"author":"ZQX-AUTOR-B","group":1}]""", nameof(ValidationProblem.WrongValue))]
    [InlineData(""","author_groups":[{"author":"ZQX-AUTOR-A","group":0}]""", nameof(ValidationProblem.AuthorWithoutOneGroup))]
    [InlineData(""","author_groups":[]""", nameof(ValidationProblem.AuthorWithoutOneGroup))]
    public void ResponseWithoutGroupsIsRefusedByTheNewContract(string authorGroups, string expected)
    {
        var validation = Validate(Encoding.UTF8.GetBytes($$"""{"occurrences":[]{{authorGroups}},"model_version":null}"""));

        Assert.Equal((null, expected), (validation.Response, validation.Problem?.ToString()));
    }

    [Fact]
    public void AnswerInTheShapeOfASingleTextIsRefused()
    {
        var validation = Validate(Encoding.UTF8.GetBytes(ContractFixture.Text("refused/item-response-without-groups.json")));

        Assert.Equal(ValidationProblem.MissingField, validation.Problem);
    }

    [Theory]
    [InlineData(/*lang=json,strict*/ """[{"author":"ZQX-AUTOR-A","group":0},{"author":"ZQX-AUTOR-A","group":0},{"author":"ZQX-AUTOR-B","group":1}]""")]
    [InlineData(/*lang=json,strict*/ """[{"author":"ZQX-AUTOR-A","group":0},{"author":"ZQX-AUTOR-B","group":1},{"author":"ZQX-AUTOR-C","group":2}]""")]
    [InlineData(/*lang=json,strict*/ """[{"author":"ZQX-AUTOR-A","group":0},{"author":"zqx-autor-b","group":1}]""")]
    public void GroupForANameTheRequestDidNotCarryOnceIsRefused(string authorGroups)
    {
        var validation = Validate(Encoding.UTF8.GetBytes($$"""{"occurrences":[],"author_groups":{{authorGroups}},"model_version":null}"""));

        Assert.Equal(ValidationProblem.AuthorWithoutOneGroup, validation.Problem);
    }

    [Fact]
    public void ItemWithoutAuthorsNeedsNoAuthorGroup()
    {
        var request = new ItemAnalysisRequest([new ItemText("texto", null)], "pt", "ZQX-REF-0908", ContractVersion.Current);

        var validation = ResponseValidator.ValidateItem(request, ContractVersion.Current, /*lang=json,strict*/ """{"occurrences":[],"author_groups":[],"model_version":null}"""u8.ToArray());

        Assert.Empty(validation.Response!.AuthorGroups);
    }

    [Fact]
    public void KindOutsideTheListIsRefusedInAnItem()
    {
        var body = $$"""
            {"occurrences":[{"text_index":0,"start":0,"end":1,"kind":"person","part_of_speech":"PROPN","syntactic_role":"obl","group":0}],
             "author_groups":{{BothAuthors}},"model_version":null}
            """;

        var validation = Validate(Encoding.UTF8.GetBytes(body));

        Assert.Equal(ValidationProblem.KindOutsideVocabulary, validation.Problem);
    }

    /// <summary>A secret kind is outside the contract (issue 1118): beside a person of another group, it still refuses the whole item.</summary>
    [Theory]
    [InlineData("CREDENTIAL")]
    [InlineData("SECRET")]
    [InlineData("PASSWORD")]
    [InlineData("TOKEN")]
    [InlineData("API_KEY")]
    [InlineData("PRIVATE_KEY")]
    public void ASecretKindRefusesTheWholeItem(string kind)
    {
        var validation = Validate(WithTwoOccurrences("PERSON", 7, kind, 3));

        Assert.Equal((null, ValidationProblem.KindOutsideVocabulary), (validation.Response, validation.Problem));
    }

    [Theory]
    [InlineData("PERSON", 3, "LOCATION", 3)]
    [InlineData("LOCATION", 3, "ORGANIZATION", 3)]
    public void GroupOfMoreThanOneKindIsRefused(string firstKind, int firstGroup, string secondKind, int secondGroup)
    {
        var validation = Validate(WithTwoOccurrences(firstKind, firstGroup, secondKind, secondGroup));

        Assert.Equal((null, ValidationProblem.GroupOfMoreThanOneKind), (validation.Response, validation.Problem));
    }

    [Theory]
    [InlineData("LOCATION", 7)]
    [InlineData("ORGANIZATION", 8)]
    public void GroupOfAnAuthorWithAnotherKindThanPersonIsRefused(string kind, int authorGroup)
    {
        var validation = Validate(WithTwoOccurrences(kind, authorGroup, kind, authorGroup));

        Assert.Equal((null, ValidationProblem.GroupOfMoreThanOneKind), (validation.Response, validation.Problem));
    }

    [Theory]
    [InlineData("PERSON", 7, "LOCATION", 3)]
    [InlineData("LOCATION", 3, "ORGANIZATION", 4)]
    [InlineData("LOCATION", 3, "LOCATION", 3)]
    [InlineData("PERSON", 7, "PERSON", 8)]
    public void EveryGroupOfOneKindIsAccepted(string firstKind, int firstGroup, string secondKind, int secondGroup)
    {
        var validation = Validate(WithTwoOccurrences(firstKind, firstGroup, secondKind, secondGroup));

        Assert.Equal([(firstKind, firstGroup), (secondKind, secondGroup)], validation.Response!.Occurrences.Select(occurrence => (occurrence.Kind, occurrence.Group)));
    }

    [Theory]
    [InlineData(-1, 7)]
    [InlineData(7, -1)]
    public void NegativeGroupIsRefused(int occurrenceGroup, int authorGroup)
    {
        var body = $$"""
            {"occurrences":[{"text_index":0,"start":0,"end":1,"kind":"PERSON","part_of_speech":"PROPN","syntactic_role":"obl","group":{{occurrenceGroup}}}],
             "author_groups":[{"author":"ZQX-AUTOR-A","group":{{authorGroup}}},{"author":"ZQX-AUTOR-B","group":8}],"model_version":null}
            """;

        var validation = Validate(Encoding.UTF8.GetBytes(body));

        Assert.Equal((null, ValidationProblem.NegativeGroup), (validation.Response, validation.Problem));
    }

    [Theory]
    [InlineData("ZqxJoão", "zqxjoao")]
    [InlineData("ZqxJoão", "ZqxJoão")]
    [InlineData("ZqxAna", "ZqxAna ")]
    [InlineData("ZqxAna Zqxlima", "ZqxAna  Zqxlima")]
    [InlineData("ZqxAna Zqxlima", "ZqxAna\u00A0Zqxlima")]
    [InlineData("ZqxNguy\u1EC5n", "zqxnguyen")]
    [InlineData("ZqxWei\u00DF", "ZQXWEISS")]
    [InlineData("Zqx\uD55C", "Zqx\u1112\u1161\u11AB")]
    [InlineData("Zqx\uD558", "Zqx\u1112\u1161")]
    [InlineData("Zqx\uAC00", "Zqx\u1100\u1161")]
    [InlineData("Zqx\uD7A3", "Zqx\u1112\u1175\u11C2")]
    public void AuthorsOfOneNameAsTheServiceComparesItMayShareAGroup(string first, string second)
    {
        var validation = ValidateAuthorsInOneGroup(first, second);

        Assert.Equal([(first, 0), (second, 0)], validation.Response!.AuthorGroups.Select(group => (group.Author, group.Group)));
    }

    [Theory]
    [InlineData("ZqxJoão", "ZqxJoana")]
    [InlineData("ZqxJoão", "ZqxJoão Zqxsilva")]
    [InlineData("ZqxAna Zqxlima", "ZqxAnaZqxlima")]
    [InlineData("Zqx\uD55C", "Zqx\uD558")]
    [InlineData("ZQX-AUTOR-A", "ZQX-AUTOR-B")]
    public void AuthorsOfDistinctNamesInOneGroupAreRefused(string first, string second)
    {
        var validation = ValidateAuthorsInOneGroup(first, second);

        Assert.Equal((null, ValidationProblem.GroupOfMoreThanOneAuthor), (validation.Response, validation.Problem));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("")]
    public void UnknownContractVersionIsRefusedForAnItem(string declared)
    {
        var validation = ResponseValidator.ValidateItem(Request, declared, WithOccurrence(0, 0, 1));

        Assert.Equal(ValidationProblem.UnknownContractVersion, validation.Problem);
    }

    [Fact]
    public void BodyThatIsNotJsonIsRefusedForAnItem()
    {
        var validation = Validate("{"u8.ToArray());

        Assert.Equal(ValidationProblem.MalformedJson, validation.Problem);
    }

    [Fact]
    public void NullRequestIsADefect()
    {
        var refusal = Assert.Throws<ArgumentNullException>(() => ResponseValidator.ValidateItem(null!, ContractVersion.Current, WithOccurrence(0, 0, 1)));

        Assert.Equal("request", refusal.ParamName);
    }

    [Fact]
    public void NullDeclaredVersionIsADefect()
    {
        var refusal = Assert.Throws<ArgumentNullException>(() => ResponseValidator.ValidateItem(Request, null!, WithOccurrence(0, 0, 1)));

        Assert.Equal("declaredContractVersion", refusal.ParamName);
    }

    private static ResponseValidation<ItemAnalysisResponse> Validate(byte[] body) => ResponseValidator.ValidateItem(Request, ContractVersion.Current, body);

    /// <summary>An item of two texts, one by each author, answered with both authors in group 0.</summary>
    private static ResponseValidation<ItemAnalysisResponse> ValidateAuthorsInOneGroup(string first, string second)
    {
        var request = new ItemAnalysisRequest([new ItemText("oi", first), new ItemText("oi", second)], "pt", "ZQX-REF-0908", ContractVersion.Current);
        var body = $$"""{"occurrences":[],"author_groups":[{"author":"{{first}}","group":0},{"author":"{{second}}","group":0}],"model_version":null}""";

        return ResponseValidator.ValidateItem(request, ContractVersion.Current, Encoding.UTF8.GetBytes(body));
    }

    private static byte[] WithOccurrence(int textIndex, int start, int end) =>
        Encoding.UTF8.GetBytes(
            $$"""
            {"occurrences":[{"text_index":{{textIndex}},"start":{{start}},"end":{{end}},"kind":"PERSON","part_of_speech":"PROPN","syntactic_role":"obl","group":7}],
             "author_groups":{{BothAuthors}},"model_version":"zqx-model-2"}
            """);

    /// <summary>Two occurrences inside the first two texts; the authors hold groups 7 and 8.</summary>
    private static byte[] WithTwoOccurrences(string firstKind, int firstGroup, string secondKind, int secondGroup) =>
        Encoding.UTF8.GetBytes(
            $$"""
            {"occurrences":[{"text_index":0,"start":0,"end":1,"kind":"{{firstKind}}","part_of_speech":"PROPN","syntactic_role":"obl","group":{{firstGroup}}},
                            {"text_index":1,"start":0,"end":3,"kind":"{{secondKind}}","part_of_speech":"PROPN","syntactic_role":"obl","group":{{secondGroup}}}],
             "author_groups":{{BothAuthors}},"model_version":"zqx-model-2"}
            """);
}
