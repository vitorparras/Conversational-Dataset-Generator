using Core.Host.Screens;

namespace Core.Host.Tests.Annotating;

/// <summary>The box and the choice as the server renders them with a key: the key the client layer listens to, the same key announced, and the key drawn beside the label.</summary>
public sealed class ChoiceComponentsTests
{
    [Fact]
    public async Task CheckboxCarriesItsKeyItsHintAndWhatItSends()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(Checkbox), new Dictionary<string, object?>
        {
            [nameof(Checkbox.Id)] = "zqx-caixa",
            [nameof(Checkbox.Caption)] = "Zqx",
            [nameof(Checkbox.Name)] = "zqx-nome",
            [nameof(Checkbox.Value)] = "zqx-valor",
            [nameof(Checkbox.Shortcut)] = "1",
            [nameof(Checkbox.Hint)] = "Dica zqx.",
            [nameof(Checkbox.ErrorOf)] = "zqx-erro",
            [nameof(Checkbox.Autofocus)] = true,
        });

        var box = page.QuerySelector("input")!;
        Assert.Equal(("zqx-nome", "zqx-valor"), (box.GetAttribute("name"), box.GetAttribute("value")));
        Assert.Equal(("1", "1"), (box.GetAttribute("data-shortcut"), box.GetAttribute("aria-keyshortcuts")));
        Assert.Equal("zqx-caixa-dica zqx-erro", box.GetAttribute("aria-describedby"));
        Assert.Equal("Dica zqx.", page.GetElementById("zqx-caixa-dica")!.TextContent);
        Assert.True(box.HasAttribute("autofocus"));
        Assert.Equal("1", page.QuerySelector("label > kbd[aria-hidden=true]")!.TextContent);
    }

    [Fact]
    public async Task CheckboxWithoutAKeySendsTrueUnderItsIdentifierAndDrawsNone()
    {
        var page = await ScreenPattern.DocumentAsync(typeof(Checkbox), new Dictionary<string, object?> { [nameof(Checkbox.Id)] = "zqx-caixa", [nameof(Checkbox.Caption)] = "Zqx" });

        var box = page.QuerySelector("input")!;
        Assert.Equal(("zqx-caixa", "true"), (box.GetAttribute("name"), box.GetAttribute("value")));
        Assert.All(new[] { "data-shortcut", "aria-keyshortcuts", "aria-describedby", "autofocus" }, absent => Assert.False(box.HasAttribute(absent)));
        Assert.Null(page.QuerySelector("kbd"));
    }

    [Theory]
    [InlineData(null, "zqx-um")]
    [InlineData("zqx-dois", "zqx-dois")]
    [InlineData("zqx-ausente", "zqx-um")]
    public async Task ChoiceGroupFocusesTheChoiceMadeOrTheFirst(string? chosen, string focused)
    {
        var page = await ScreenPattern.DocumentAsync(typeof(ChoiceGroup), new Dictionary<string, object?>
        {
            [nameof(ChoiceGroup.Name)] = "zqx",
            [nameof(ChoiceGroup.Legend)] = "Zqx",
            [nameof(ChoiceGroup.Options)] = new ChoiceGroup.Option[] { new("zqx-um", "Um"), new("zqx-dois", "Dois") { Shortcut = "e" } },
            [nameof(ChoiceGroup.Value)] = chosen,
            [nameof(ChoiceGroup.Autofocus)] = true,
        });

        Assert.Equal(focused, Assert.Single(page.QuerySelectorAll("[autofocus]")).GetAttribute("value"));
        Assert.Equal("zqx-dois", Assert.Single(page.QuerySelectorAll("[data-shortcut=e][aria-keyshortcuts=e]")).GetAttribute("value"));
        Assert.Equal("e", Assert.Single(page.QuerySelectorAll("label > kbd[aria-hidden=true]")).TextContent);
    }
}
