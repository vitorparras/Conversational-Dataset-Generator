namespace Core.Host.Domains;

/// <summary>The situation of a grant, as of now.</summary>
public enum GrantSituation
{
    /// <summary>Valid, and not ending within the lead of the notice.</summary>
    InForce,

    /// <summary>Valid, and ending within the lead of the notice.</summary>
    EndsSoon,

    /// <summary>Past its last day.</summary>
    Expired,

    /// <summary>Revoked, by a person or by the command, or renewed.</summary>
    Revoked,
}
