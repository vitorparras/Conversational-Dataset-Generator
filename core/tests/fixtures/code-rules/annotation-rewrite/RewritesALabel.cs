namespace Fixture.AnnotationRewrite;

internal static class RewritesALabel
{
    public const string Update = "UPDATE content.annotation SET principal = 'zqx-cat-b'";

    public static string Delete(long id) => $"DELETE FROM ONLY content.annotation WHERE id = {id}";

    public const string Raw = """
        TRUNCATE TABLE content.annotation
        """;

    public const string Upsert = "INSERT INTO content.annotation (id) VALUES (@id) ON CONFLICT (id) DO UPDATE SET principal = EXCLUDED.principal";

    public const string Merge = "MERGE INTO content.annotation USING other ON true WHEN MATCHED THEN DELETE";

    public const string Quoted = "update \"content\" . \"annotation\" set principal = 'zqx-cat-b'";

    private const string Verb = "TRUNCATE content.assignment, ";
    private const string Table = "content.annotation";

    public const string Joined = Verb + Table + " CASCADE";
}
