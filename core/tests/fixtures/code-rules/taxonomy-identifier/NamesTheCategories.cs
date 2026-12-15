namespace Zqx.Fixtures;

internal static class NamesTheCategories
{
    internal const string First = "zqx-cat-a";

    internal static readonly string[] Walked = ["zqx-outra", "zqx-tipo-k"];

    internal enum Category
    {
        ZqxTipoM1,
        ZQX_CAT_B,
    }

    // The axis zqx-escala, named in a comment.
    internal static int Count => 2;
}
