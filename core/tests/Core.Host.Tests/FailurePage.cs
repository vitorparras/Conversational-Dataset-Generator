using AngleSharp.Html.Parser;

namespace Core.Host.Tests;

/// <summary>The page of a failure, as a test reads it.</summary>
internal static class FailurePage
{
    /// <summary>Where the button that tries again leads, as it is written in the page; empty when it is the address of the page itself.</summary>
    internal static string AgainOf(string page) => Assert.IsType<string>(
        Assert.Single(new HtmlParser().ParseDocument(page).QuerySelectorAll("main a"), link => link.TextContent.Trim() == "Tentar de novo").GetAttribute("href"));
}
