namespace Core.Ingestion.Sanitizing;

/// <summary>The type written in place of what was removed; the marker says what it was, never a character of it.</summary>
public enum SanitizationMarker
{
    /// <summary>An occurrence the policy removes; written as [dado].</summary>
    Data = 0,

    /// <summary>A document number, a bank account, a plate or a device identifier, removed by its form; written as [documento].</summary>
    Document = 1,

    /// <summary>A telephone or an electronic address, removed by its form; written as [contato].</summary>
    Contact = 2,

    /// <summary>A date written in the text; written as [data].</summary>
    Date = 3,
}
