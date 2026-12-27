namespace Core.Persistence.ServerGuarantees;

/// <summary>How one line of the server's log stands against the chain in the interval it was read with.</summary>
public enum AuditLineVerdict
{
    /// <summary>The line is of a table and a command the map compares, and the server saw no more of them, for the role, than the chain holds events for.</summary>
    Conforms,

    /// <summary>The server saw more of the line's table and command, for the role, than the chain holds events for, and no known reason explains it.</summary>
    WithoutEvent,

    /// <summary>The map does not compare the line's table and command, the line is of a read that opens no text, or it is of another database than the application's.</summary>
    NotCompared,
}
