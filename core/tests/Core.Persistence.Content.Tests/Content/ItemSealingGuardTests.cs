using Core.Persistence.Content;

namespace Core.Persistence.Tests.Content;

/// <summary>The key of a row seals only a text given for a column given: the refusal names what is missing.</summary>
public sealed class ItemSealingGuardTests
{
    [Fact]
    public void ATextForNoColumnIsRefusedByTheColumn()
    {
        using var custody = SyntheticCustody.Holding("texto-bruto/7/v1");
        using var sealing = custody.Content.Begin(ContentColumns.ItemKey, 7);

        var refused = Assert.Throws<ArgumentNullException>(() => sealing.Seal(null!, "texto sintetico"));

        Assert.Equal("column", refused.ParamName);
    }

    [Fact]
    public void AColumnWithNoTextIsRefusedByTheText()
    {
        using var custody = SyntheticCustody.Holding("texto-bruto/7/v1");
        using var sealing = custody.Content.Begin(ContentColumns.ItemKey, 7);

        var refused = Assert.Throws<ArgumentNullException>(() => sealing.Seal(ContentColumns.RawText, null!));

        Assert.Equal("text", refused.ParamName);
    }

    [Fact]
    public void AColumnOfAnotherPurposeIsRefusedWithTheReason()
    {
        using var custody = SyntheticCustody.Holding("texto-bruto/7/v1");
        using var sealing = custody.Content.Begin(ContentColumns.ItemKey, 7);

        var refused = Assert.Throws<ArgumentException>(() => sealing.Seal(ContentColumns.Entries, "texto sintetico"));

        Assert.Equal("The key of the row was not drawn for the purpose of the column. (Parameter 'column')", refused.Message);
    }
}
