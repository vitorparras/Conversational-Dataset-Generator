namespace Fixture.AnnotationRewrite;

internal static class OnlyReadsAndAppends
{
    public const string Append = "INSERT INTO content.annotation (principal) VALUES (@principal) RETURNING id";

    public const string AppendOnce = "INSERT INTO content.annotation (principal) VALUES (@principal) ON CONFLICT DO NOTHING";

    public const string Read = "SELECT principal FROM " + "content.annotation" + " ORDER BY id";

    public const string OtherTable = "UPDATE content.annotation_draft SET kept_at = @at WHERE id = @id";

    public const string TouchedByAnother = "UPDATE content.assignment SET ended_at = @at WHERE item_id IN (SELECT item_id FROM content.annotation)";

    public const string Sentence = "the update of a version leaves every content.annotation as it was, and none is ever deleted from content.annotation";
}
