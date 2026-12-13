using System.Text.RegularExpressions;
using Core.Persistence.Custody;

namespace Core.Host.Tests.Refusals;

/// <summary>
/// The template of every route whose refusal goes to the chain becomes a reference the chain takes, so that no such refusal turns into an error in place of the 404. The pages of
/// everyone are out: a session is refused there only while its password must change, which stays in the log alone.
/// </summary>
public sealed partial class RefusalReferenceTests
{
    public static TheoryData<string> Templates =>
        [.. MappedRoutes.Read().Where(route => !route.Open && route.Access is not { Functions: null }).Select(route => route.Pattern).Distinct(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Templates))]
    public void EveryMappedTemplateBecomesAReferenceOfTheShapeTheChainTakes(string template)
    {
        var reference = CustodyEvent.AccessRefused(1, CustodyReason.RouteNotReached, template).Reference;

        Assert.Matches(ChainShape(), reference);
    }

    // The shape of custody_event_access_refused_shape, words of lowercase letters and hyphens, at most ten, within the 64 characters every reference of the chain keeps to.
    [GeneratedRegex("^(?=.{1,64}$)[a-z-]+(/[a-z-]+){0,9}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ChainShape();
}
