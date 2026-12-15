namespace Core.Host.Marking;

/// <summary>
/// The openings of the form on the screen, kept in memory for a working day, up to a limit per person: the page carries only a random opening, and the load of the form stays here with the
/// person, the domain and the item it was shown for. An opening lost in a restart is unknown, and the screen gives the form back with what was marked and a new one.
/// </summary>
internal sealed class OpenedForms
{
    private readonly FormTokens<OpenedForm> openings;

    internal OpenedForms(TimeProvider time) => openings = new FormTokens<OpenedForm>(time);

    /// <summary>Keeps the load the form was served with and gives the opening that names it.</summary>
    internal string Open(ServedForm target, string load) => openings.Keep(target, new OpenedForm(load));

    /// <summary>The form opened, when it is known, unexpired, and was shown to the same person for the same item of the same domain; otherwise none.</summary>
    internal OpenedForm? Of(string? opening, ServedForm asked) => openings.Of(opening, asked);
}
