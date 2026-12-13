using Core.Persistence.Content;
using Core.Persistence.Content.Reading;
using Core.Persistence.Content.Sealing;
using Core.Persistence.Content.Writing;
using Core.Persistence.Custody;
using Core.Persistence.Custody.Chain;
using Core.Persistence.Tests.Fixtures;
using Npgsql;

namespace Core.Persistence.Tests.Content;

/// <summary>
/// The loss an item declares when its material was accommodated into a form that is not exactly its own (issue 81): the form it received and the codes of what was lost are written in the
/// insert of the item (CA-1), come back with it on any later reading (CA-2), belong to the item and not to the batch (CA-3), are nothing for an item that fits exactly (CA-4), and cannot be left
/// out of an accommodated item, by the type or by the database, the owner included (CA-5).
/// </summary>
[Trait("Category", "Database")]
public sealed class ItemAccommodationTests
{
    private const string Raw = "texto bruto sintetico zqx";
    private const string Sanitized = "texto sanitizado sintetico zqx";
    private const string Insertion =
        "INSERT INTO content.item_text (domain_id, batch_id, raw_text, dek_epoch, dek_wrapped, accommodated_into, losses) "
        + "VALUES (1, 1, decode('a1', 'hex'), 1, decode('c3', 'hex'), @into, @losses) RETURNING id";
    private const string Held = "SELECT coalesce(accommodated_into, '-') || ':' || losses FROM content.item_text WHERE id = @id";
    private const string CheckViolation = "23514";

    [DatabaseFact]
    public async Task ItemAccommodatedIsWrittenWithTheFormItReceivedAndTheCodesOfWhatWasLost()
    {
        await using var world = await ContentWorld.CreateAsync();
        var accommodation = new ItemAccommodation("document", ["author", "instant", "replies_to"]);

        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, accommodation: accommodation), TestContext.Current.CancellationToken);
        var result = await ReadAsync(world, item, ContentColumns.RawText);

        Assert.Equal((ContentReadOutcome.Read, Raw, "document:author,instant,replies_to"), (result.Outcome, result.Text, Declared(result)));
        Assert.Equal("document:author,instant,replies_to", await world.OwnerInDomainAsync(1, Held, ("id", item)));
    }

    [DatabaseFact]
    public async Task LossIsStillReachableOnEveryLaterReadingOfTheItem()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(
            1, new NewItemText(Raw, accommodation: new ItemAccommodation("labeled_sequence", ["author"])) { Sanitization = ItemTexts.Sanitization(Sanitized) }, TestContext.Current.CancellationToken);
        _ = await world.Writer.AddItemTextAsync(1, new NewItemText("outro texto sintetico zqx"), TestContext.Current.CancellationToken);

        var first = await ReadAsync(world, item, ContentColumns.RawText);
        var again = await ReadAsync(world, item, ContentColumns.RawText);
        var sanitized = await ReadAsync(world, item, ContentColumns.SanitizedText);
        using var custody = SyntheticCustody.Holding(ContentWorld.Labels);
        var elsewhere = await new ProtectedContentReader(world.DataSource, custody.Content, new CustodyChain(world.DataSource))
            .ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), ContentColumns.RawText, 1, item), TestContext.Current.CancellationToken);

        Assert.All(
            [first, again, sanitized, elsewhere],
            read => Assert.Equal("labeled_sequence:author", Declared(read)));
    }

    [DatabaseFact]
    public async Task TwoItemsOfTheSameBatchAnswerEachForItsOwnLoss()
    {
        await using var world = await ContentWorld.CreateAsync();
        var token = TestContext.Current.CancellationToken;
        var asDocument = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, accommodation: new ItemAccommodation("document", ["author", "instant"])), token);
        var asComment = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw, accommodation: new ItemAccommodation("comment", ["replies_to"])), token);
        var exact = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw), token);

        var document = await ReadAsync(world, asDocument, ContentColumns.RawText);
        var comment = await ReadAsync(world, asComment, ContentColumns.RawText);
        var fits = await ReadAsync(world, exact, ContentColumns.RawText);

        Assert.Equal(
            ("document:author,instant", "comment:replies_to", "-"),
            (Declared(document), Declared(comment), Declared(fits)));
        Assert.Equal(0L, await world.ScalarAsync(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'content' AND table_name = 'ingestion_batch' AND column_name IN ('accommodated_into', 'losses')"));
    }

    [DatabaseFact]
    public async Task ItemThatFitsExactlyHasNoFormReceivedAndNoLoss()
    {
        await using var world = await ContentWorld.CreateAsync();

        var item = await world.Writer.AddItemTextAsync(1, new NewItemText(Raw), TestContext.Current.CancellationToken);
        var result = await ReadAsync(world, item, ContentColumns.RawText);

        Assert.Equal(("-", "-:"), (Declared(result), await world.OwnerInDomainAsync(1, Held, ("id", item))));
    }

    [Fact]
    public void AccommodationCannotBeBuiltWithoutALossOrWithAnythingButCodes()
    {
        _ = Assert.Throws<ArgumentException>(() => new ItemAccommodation("document", []));
        _ = Assert.Throws<ArgumentException>(() => new ItemAccommodation("Document", ["author"]));
        _ = Assert.Throws<ArgumentException>(() => new ItemAccommodation("document", ["o autor foi perdido"]));
        _ = Assert.Throws<ArgumentException>(() => new ItemAccommodation("document", [string.Empty]));
        _ = Assert.Throws<ArgumentNullException>(() => new ItemAccommodation("document", null!));
        _ = Assert.Throws<ArgumentNullException>(() => new ItemAccommodation(null!, ["author"]));
        Assert.Equal(["author"], new ItemAccommodation("document", ["author", "author"]).Losses);
    }

    [Fact]
    public void EachRefusalOfTheBuildingSaysWhichArgumentIsWrongAndWhy()
    {
        var noForm = Assert.Throws<ArgumentException>(() => new ItemAccommodation("Document", ["author"]));
        var noLoss = Assert.Throws<ArgumentException>(() => new ItemAccommodation("document", []));
        var badLoss = Assert.Throws<ArgumentException>(() => new ItemAccommodation("document", ["author", "Instant"]));

        Assert.Equal(("form", "losses", "losses"), (noForm.ParamName, noLoss.ParamName, badLoss.ParamName));
        Assert.StartsWith("The form is a code in lowercase, digits and underscores.", noForm.Message, StringComparison.Ordinal);
        Assert.StartsWith("An item accommodated declares at least one loss.", noLoss.Message, StringComparison.Ordinal);
        Assert.StartsWith("A loss is a code in lowercase, digits and underscores.", badLoss.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("author", "instant")]
    [InlineData("instant", "author")]
    public void OneLossThatIsNotACodeAmongLossesThatAreRefusesTheWholeWhicheverPlaceItTakes(string first, string second)
    {
        _ = Assert.Throws<ArgumentException>(() => new ItemAccommodation("document", [first, second, "Not a code"]));
        _ = Assert.Throws<ArgumentException>(() => new ItemAccommodation("document", ["Not a code", first, second]));
        Assert.Equal([first, second], new ItemAccommodation("document", [first, second]).Losses);
    }

    [Theory]
    [InlineData("a0")]
    [InlineData("a9")]
    [InlineData("a_")]
    [InlineData("az")]
    [InlineData("a0z9_5")]
    public void CodesMadeOfLowercaseDigitsAndUnderscoresAreAcceptedAtTheEdgesOfEachRange(string code)
    {
        var accommodation = new ItemAccommodation(code, [code]);

        Assert.Equal((code, code), (accommodation.Form, Assert.Single(accommodation.Losses)));
    }

    [Theory]
    [InlineData("a/")]
    [InlineData("a:")]
    [InlineData("a`")]
    [InlineData("a{")]
    [InlineData("a@")]
    [InlineData("a[")]
    [InlineData("0a")]
    [InlineData("_a")]
    public void CharactersJustOutsideEachRangeAndADigitOrUnderscoreFirstAreRefusedAsFormAndAsLoss(string code)
    {
        var asForm = Assert.Throws<ArgumentException>(() => new ItemAccommodation(code, ["author"]));
        var asLoss = Assert.Throws<ArgumentException>(() => new ItemAccommodation("document", [code]));

        Assert.Equal(("form", "losses"), (asForm.ParamName, asLoss.ParamName));
    }

    [Fact]
    public void CodeOfSixtyThreeCharactersIsAcceptedAndOneOfSixtyFourIsNot()
    {
        var longest = new string('a', 63);

        Assert.Equal(longest, new ItemAccommodation(longest, [longest]).Form);
        _ = Assert.Throws<ArgumentException>(() => new ItemAccommodation(longest + "a", ["author"]));
    }
    [Fact]
    public void NoWayOfBuildingTheAccommodationLeavesTheLossesOut()
    {
        var constructors = typeof(ItemAccommodation).GetConstructors();

        Assert.All(constructors, constructor => Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType == typeof(IReadOnlyCollection<string>)));
    }

    [DatabaseTheory]
    [InlineData("document", new string[0], "item_text_accommodation_declares_loss")]
    [InlineData(null, new[] { "author" }, "item_text_accommodation_declares_loss")]
    [InlineData("poem", new[] { "author" }, "item_text_accommodated_into_listed")]
    [InlineData("document", new[] { "O autor foi perdido" }, "item_text_losses_are_codes")]
    [InlineData("document", new[] { "author", "" }, "item_text_losses_are_codes")]
    public async Task DatabaseRefusesAnItemAccommodatedWithNoLossAndOneWithLossThatWasNotAccommodatedTheOwnerIncluded(string? into, string[] losses, string constraint)
    {
        await using var world = await ContentWorld.CreateAsync();

        var asApplication = await Assert.ThrowsAsync<PostgresException>(() => world.InDomainAsync(1, Insertion, ("into", (object?)into ?? DBNull.Value), ("losses", string.Join(',', losses))));
        var asOwner = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(1, Insertion, ("into", (object?)into ?? DBNull.Value), ("losses", string.Join(',', losses))));

        Assert.Equal((CheckViolation, constraint, CheckViolation, constraint), (asApplication.SqlState, asApplication.ConstraintName, asOwner.SqlState, asOwner.ConstraintName));
        Assert.Equal(0L, await world.ScalarAsync("SELECT count(*) FROM content.item_text"));
    }

    [DatabaseFact]
    public async Task WhatAnItemDeclaresNeverChangesAfterTheInsertNotEvenForTheOwner()
    {
        await using var world = await ContentWorld.CreateAsync();
        var item = await world.Writer.AddItemTextAsync(
            1, new NewItemText(Raw, accommodation: new ItemAccommodation("document", ["author"])), TestContext.Current.CancellationToken);

        var erased = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(
            1, "UPDATE content.item_text SET accommodated_into = NULL, losses = '' WHERE id = @id RETURNING id", ("id", item)));
        var changed = await Assert.ThrowsAsync<PostgresException>(() => world.OwnerInDomainAsync(
            1, "UPDATE content.item_text SET losses = 'instant' WHERE id = @id RETURNING id", ("id", item)));

        Assert.Equal(("CE006", "CE006", "document:author"), (erased.SqlState, changed.SqlState, await world.OwnerInDomainAsync(1, Held, ("id", item))));
    }

    private static string Declared(ContentReadResult read) => read.Accommodation is null ? "-" : $"{read.Accommodation.Form}:{string.Join(',', read.Accommodation.Losses)}";

    private static Task<ContentReadResult> ReadAsync(ContentWorld world, long item, ProtectedColumn column) =>
        world.Reader.ReadAsync(new ContentRead(ContentActor.Of(SystemWork.GuaranteeCheck), column, 1, item), TestContext.Current.CancellationToken);
}
