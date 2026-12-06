using System.Reflection;
using Core.Host.Screens;
using Microsoft.AspNetCore.Components;

namespace Core.Host.Tests;

/// <summary>Whoever draws a screen picks how each button stands out: a button without a kind does not build, so none becomes the primary one in silence.</summary>
public sealed class ButtonKindTests
{
    [Fact]
    public void TheKindOfAButtonIsRequiredByTheBuild()
    {
        var kind = typeof(Button).GetProperty(nameof(Button.Kind))!;

        Assert.NotNull(kind.GetCustomAttribute<EditorRequiredAttribute>());
    }
}
