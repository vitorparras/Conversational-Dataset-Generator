namespace Core.Persistence.Content.Glossary;

/// <summary>Where an entry of the glossary is between being written and holding.</summary>
public enum GlossaryEntryState
{
    /// <summary>Its example was looked for in the material and not found, and who annotates sees it.</summary>
    Holds,

    /// <summary>It waits for the check of its example, or is being checked.</summary>
    Checking,

    /// <summary>Its example occurs in the material, or a text could not be opened to say, and it never holds.</summary>
    Refused,
}
