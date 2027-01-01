namespace Core.Persistence.Content.Reporting;

/// <summary>Why a span of a text was reported as personal data: a closed list, so that nobody types what was found.</summary>
public enum ReportMotive
{
    /// <summary>A name or a nickname.</summary>
    Name,

    /// <summary>A place described.</summary>
    Place,

    /// <summary>It identifies someone by the context.</summary>
    Context,

    /// <summary>A way of reaching someone.</summary>
    Contact,

    /// <summary>A credential or a secret, which is removed as personal data is.</summary>
    Credential,

    /// <summary>Any other personal data.</summary>
    Other,
}
