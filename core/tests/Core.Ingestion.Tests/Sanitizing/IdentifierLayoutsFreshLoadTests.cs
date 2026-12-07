using System.Reflection;
using System.Runtime.Loader;
using Core.Ingestion.Sanitizing;

namespace Core.Ingestion.Tests.Sanitizing;

/// <summary>
/// The layouts of the numbers are a table built once, when the type is first used, so a test that only finds numbers sees the table of the first use of the process. Here the
/// assembly is loaded a second time, in a context of its own, so that the table is built again and what it holds is what the code declares.
/// </summary>
public sealed class IdentifierLayoutsFreshLoadTests
{
    private static readonly string[] Declared =
    [
        "3.3.3.2 Document", "2.3.3.4.2 Document", "2.3.3.1 Document", "3.5.2.1 Document", "2.6.6.1 Document", "2.4.4 Contact", "2.5.4 Contact", "2.2.5.4 Contact",
    ];

    [Fact]
    public void LayoutsOfAFreshLoadOfTheAssemblyAreTheOnesTheCodeDeclares()
    {
        var context = new AssemblyLoadContext("identifier-layouts-fresh", isCollectible: true);
        try
        {
            var numbers = context.LoadFromAssemblyPath(typeof(TrailJson).Assembly.Location).GetType("Core.Ingestion.Sanitizing.IdentifierNumbers", throwOnError: true)!;
            var layouts = (Array)numbers.GetField("Layouts", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

            var found = layouts.Cast<object>().Select(Written);

            Assert.Equal<IEnumerable<string>>(Declared, found);
        }
        finally
        {
            context.Unload();
        }
    }

    private static string Written(object layout)
    {
        var type = layout.GetType();
        var widths = (int[])type.GetProperty("Widths")!.GetValue(layout)!;
        return $"{string.Join('.', widths)} {type.GetProperty("Marker")!.GetValue(layout)}";
    }
}
