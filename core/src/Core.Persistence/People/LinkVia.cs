namespace Core.Persistence.People;

/// <summary>The way a link that resets a password goes to the person, chosen when it is issued.</summary>
public enum LinkVia
{
    /// <summary>By e-mail, to the address the person keeps.</summary>
    Email,

    /// <summary>By hand: the page shows the link once, to whoever administers, who gives it to the person.</summary>
    Manual,
}
