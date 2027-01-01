using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Tests.Fixtures;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The isolation of two domains that both hold material, annotation and measure: every reading of content the system exposes brings something of its own domain, nothing of the other and nothing with no
/// domain declared, as the application and as the owner of the tables, and the text of one does not open with the key of the other.
/// </summary>
[Trait("Category", "Database")]
public sealed class PopulatedDomainsTests
{
    private const string Raw = "texto bruto sintetico zqx";

    [DatabaseTheory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task EveryReadBringsSomethingOfItsOwnDomain(int domain)
    {
        await using var reads = await DomainReads.CreateAsync();

        var askings = await reads.AskingsAsync(domain);

        Assert.Empty(reads.Names.Except(askings.Keys, StringComparer.Ordinal));
    }

    [DatabaseTheory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public async Task NoReadBringsAnythingOfTheOther(int domain, int other)
    {
        await using var reads = await DomainReads.CreateAsync();
        var askings = new[] { await reads.AskingsAsync(domain), await reads.AskingsAsync(other) };
        var beside = await reads.AnswersAsync(domain, askings);
        await reads.RemoveAsync(other);

        var alone = await reads.AnswersAsync(domain, askings);

        Assert.NotEmpty(beside);
        Assert.Empty(beside.Where(answer => answer.Value != alone[answer.Key]));
    }

    [DatabaseFact]
    public async Task NoReadBringsAnythingWithNoDomainDeclared()
    {
        await using var reads = await DomainReads.CreateAsync();
        var askings = new[] { await reads.AskingsAsync(1), await reads.AskingsAsync(2) };

        var answers = await reads.AnswersAsync(null, askings);

        Assert.NotEmpty(answers);
        Assert.Empty(answers.Where(answer => answer.Value.Length > 0));
    }

    [DatabaseFact]
    public async Task NothingElseOutsideTheContentSaysTheDomainOfARow()
    {
        await using var database = await ScratchDatabase.MigratedAsync();

        var outside = await database.FirstColumnAsOwnerAsync(
            "SELECT c.relname::text FROM pg_class c JOIN pg_attribute a ON a.attrelid = c.oid WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p', 'v', 'm') AND a.attname = 'domain_id' ORDER BY 1");

        Assert.Equal(["content_domain", "domain_grant", "item_condition"], outside);
    }

    [DatabaseTheory]
    [InlineData(1, "texto-bruto/1/v1", 2)]
    [InlineData(2, "texto-bruto/2/v1", 1)]
    public async Task MaterialOfOneDoesNotOpenWithTheKeyOfTheOther(int domain, string label, int other)
    {
        var token = TestContext.Current.CancellationToken;
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(domain, ItemTexts.Of(Raw), token);
        using var ofTheOther = SyntheticCustody.Holding(ContentWorld.Labels.Where(held => held.Contains($"/{other}/", StringComparison.Ordinal)));
        var read = new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.RawText, domain, item);

        var refused = await world.ReaderWith(ofTheOther).ReadAsync(read, token);
        var opened = await world.Reader.ReadAsync(read, token);

        Assert.Equal((ContentReadOutcome.LabelMissing, label, null), (refused.Outcome, refused.Label, refused.Text));
        Assert.Equal((ContentReadOutcome.Read, Raw), (opened.Outcome, opened.Text));
    }
}
