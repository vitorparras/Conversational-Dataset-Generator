namespace Core.Host.Endpoints;

/// <summary>
/// What the route of a screen declares of who reaches it (policy 006, decision 0051): the functions, and the caption and the place of its entry in the menu.
/// Nothing is reached by omission: a page asked of a route behind the session that declares nothing is answered as a route that does not exist, so the pages and the routes
/// everyone who entered may open, the start and the exit, the own account and the routes that judge the function inside, say so with <see cref="Everyone"/>, never by leaving the mark out.
/// </summary>
internal sealed class ScreenAccess
{
    private ScreenAccess(IEnumerable<string>? functions, string? caption, int place, bool withoutGrant = false)
    {
        WithoutGrant = withoutGrant;
        Functions = functions;
        Caption = caption;
        Place = place;
    }

    /// <summary>The mark of a page or a route everyone who entered may open, whatever the function; it has no entry in the menu.</summary>
    internal static ScreenAccess Everyone { get; } = new(functions: null, caption: null, place: 0);

    /// <summary>
    /// The mark of a route of everyone that answers too a person whose password another person set, before they change it: the change of the password and the exit.
    /// Every other route sends that person to the change first.
    /// </summary>
    internal static ScreenAccess BeforeChange { get; } = new(functions: null, caption: null, place: 0) { AnswersBeforeChange = true };

    /// <summary>The functions that reach the screen; none for a page of everyone.</summary>
    internal IEnumerable<string>? Functions { get; }

    /// <summary>The words of the entry in the menu; none for a page that has no entry.</summary>
    internal string? Caption { get; }

    /// <summary>Where the entry stands in the menu, which lists the entries by this place and never by the order the routes were mapped in.</summary>
    internal int Place { get; }

    /// <summary>Whether the route answers its functions with no domain granted, as a list that is then empty and says why; the menu still lists it only with a domain granted.</summary>
    internal bool WithoutGrant { get; }

    /// <summary>The functions that reach the screen and find no entry of it in the menu, since another screen leads them to it.</summary>
    internal IEnumerable<string> UnlistedTo { get; private init; } = [];

    /// <summary>Whether the route answers a person whose password another person set, before they change it (<see cref="BeforeChange"/>).</summary>
    internal bool AnswersBeforeChange { get; private init; }

    /// <summary>The screen of the functions given and no entry in the menu, such as the page that confirms an act, which one reaches from the screen that asks for it.</summary>
    internal static ScreenAccess WithoutEntry(params string[] functions) => new(functions, caption: null, place: 0);

    /// <summary>The screen of the functions given, with its entry in the menu at the place given.</summary>
    internal static ScreenAccess Of(string caption, int place, params string[] functions) => new(functions, caption, place);

    /// <summary>The screen of the functions given that answers them with no domain granted, with its entry in the menu at the place given for whoever has a domain granted.</summary>
    internal static ScreenAccess OfFunction(string caption, int place, params string[] functions) => new(functions, caption, place, withoutGrant: true);

    /// <summary>The same screen, reached too by the functions given, whose menu does not list it.</summary>
    internal ScreenAccess AndUnlisted(params string[] functions) => new([.. Functions ?? [], .. functions], Caption, Place, WithoutGrant) { UnlistedTo = functions };

    /// <summary>A page of the functions given with no entry in the menu, such as the confirmation of an action that a screen of the menu leads to.</summary>
    internal static ScreenAccess Unlisted(params string[] functions) => new(functions, caption: null, place: 0);
}
