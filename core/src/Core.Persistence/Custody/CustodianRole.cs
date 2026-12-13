namespace Core.Persistence.Custody;

/// <summary>The two guards that answer to a person (operacao/002 and 010), which one person never holds at once.</summary>
public enum CustodianRole
{
    /// <summary>The guard of the key of the reversal.</summary>
    Key,

    /// <summary>The owner credential of the database.</summary>
    Database,
}
