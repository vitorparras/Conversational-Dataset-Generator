using System.Globalization;
using Core.Persistence.Custody;

namespace Core.Persistence.Content;

/// <summary>
/// Who a content transaction acts for, declared with the domain: a person, who sees the domain only while holding a grant in force in it, or a work of the system, by its name.
/// </summary>
public sealed record ContentActor
{
    private ContentActor(string declared, CustodyAuthor author)
    {
        Declared = declared;
        Author = author;
    }

    /// <summary>The value the transaction declares, which the database reads.</summary>
    internal string Declared { get; }

    /// <summary>The author an event written on behalf of this actor names.</summary>
    internal CustodyAuthor Author { get; }

    /// <summary>A person of the registry.</summary>
    /// <param name="personId">The identifier of the person; a value that is not positive is refused.</param>
    public static ContentActor Person(long personId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personId);
        return new ContentActor("person:" + personId.ToString(CultureInfo.InvariantCulture), CustodyAuthor.Person(personId));
    }

    /// <summary>A work of the system, which signs its events as the system.</summary>
    /// <param name="work">The work.</param>
    public static ContentActor Of(SystemWork work) => new("system:" + NameOf(work), CustodyAuthor.System);

    private static string NameOf(SystemWork work) => work switch
    {
        SystemWork.SanitizationRerun => "sanitization_rerun",
        SystemWork.Rotation => "rotation",
        SystemWork.Rewrap => "rewrap",
        SystemWork.Copy => "copy",
        SystemWork.RecoveryRehearsal => "recovery_rehearsal",
        SystemWork.GuaranteeCheck => "guarantee_check",
        SystemWork.SubmissionCleanUp => "submission_cleanup",
        SystemWork.Taxonomy => "taxonomy",
        SystemWork.Assignment => "assignment",
        SystemWork.DraftDiscard => "draft_discard",
        SystemWork.GlossaryCheck => "glossary_check",
        _ => throw new ArgumentOutOfRangeException(nameof(work), work, "The work is not one the database knows."),
    };
}
