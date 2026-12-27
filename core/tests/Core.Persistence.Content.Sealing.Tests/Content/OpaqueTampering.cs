namespace Core.Persistence.Tests.Content;

/// <summary>
/// The tampering of criterion 4 of requirement 003, shared by the tests that run it: seven parts of the texts and three of the keys. Each tampering takes a dump and a reading
/// of every file of the server, once for the texts and once for each key, so each group is a test of a class of its own, which runs beside the other tests of the storage and not
/// after them. The columns are split because the coverage the mutation testing captures runs one test at a time and gives each 30 s, and a test past it fails the whole part: the
/// five keys in one test took 25 s there, and four texts up to 27 s. One test per column would seed the storage once per column for each mutant the seeding reaches.
/// </summary>
internal static class OpaqueTampering
{
    /// <summary>The most columns one test tampers with and stays well within the time the mutation testing gives a test: three, about 5 s each when five keys were searched.</summary>
    public const int MostColumnsPerTest = 3;

    /// <summary>Where the texts, in ordinal order, are split among the seven tests that tamper with them: the first ones take the larger parts when they do not divide evenly.</summary>
    public static int TextSeventh => (OpaqueStorage.TextColumns.Count + 6) / 7;

    /// <summary>Where the keys, in ordinal order, are split among the three tests that tamper with them: the first ones take the larger parts when they do not divide evenly.</summary>
    public static int KeyThird => (OpaqueStorage.KeyColumnsWrapped.Count + 2) / 3;

    /// <summary>
    /// Writes the columns of the slice of the group in clear one after another, and after each the detector names, among every protected column, exactly the ones written so far, the
    /// keys found in the files too. The whole group, not only the slice, is the one the storage was seeded with.
    /// </summary>
    public static async Task TamperOneAfterAnotherAsync(IReadOnlyList<string> group, Func<OpaqueStorage.Material, IEnumerable<string>> seeded, Range slice)
    {
        await using var world = await ContentWorld.CreateAsync();
        var material = await OpaqueStorage.SeedAsync(world);
        Assert.Equal(group.Order(StringComparer.Ordinal), seeded(material).Order(StringComparer.Ordinal));
        var tampered = new List<string>();

        foreach (var column in group.Order(StringComparer.Ordinal).ToArray()[slice])
        {
            await WriteInClearAsync(world, column, material.InClear(column));
            tampered.Add(column);
            var observation = await OpaqueStorage.ObserveAsync(world, material);
            Assert.Equal(tampered, OpaqueStorage.ColumnsShown(observation, material, [.. material.Columns]));
            // The files of the server hold the key written in clear, raw as a bytea is stored: a search that never matched raw bytes would let a key through while the dump alone caught it.
            Assert.Equal(tampered.Where(material.Keys.ContainsKey).Order(StringComparer.Ordinal), observation.KeysInFiles.Order(StringComparer.Ordinal));
        }
    }

    /// <summary>The defect the detector exists for: the column holds the text as it is, bytes of the text and no envelope, put there by whoever the path of the application does not bind.</summary>
    private static async Task WriteInClearAsync(ContentWorld world, string column, byte[] clear)
    {
        var parts = column.Split('.');
        // The content changes only by the emptying or the rerun (CE004), a key is wrapped again only with the event of the rotation (CE005) and a pseudonymized text comes only with its
        // map (CE005): triggers that fire for the owner too. Whoever writes in clear sets them aside for the one statement, as an owner would.
        var table = $"{parts[0]}.{parts[1]}";
        string[] gates = parts[1] switch
        {
            "item_text" => ["emptied_content_is_final", "item_change_needs_event", "resanitization_needs_rerun", "resanitized_needs_pseudonymized", "pseudonymized_needs_map"],
            "reversal_map" => ["emptied_content_is_final", "map_change_needs_event"],
            "date_shift" => ["date_shift_change_is_bounded"],
            "reversal_request" => ["reversal_request_change_is_bounded"],
            "criterion_decision" => ["criterion_decision_change_is_bounded"],
            "glossary_entry" => ["glossary_entry_change_is_bounded"],
            "glossary_doubt" => ["glossary_doubt_change_is_bounded"],
            "export_request" => ["export_request_change_is_bounded"],
            _ => ["origin_change_is_bounded"],
        };
        // nosemgrep: sql-concatenation-csharp interpolates the names of a column read from the catalog of a throwaway database, never input.
        var statement = string.Concat(gates.Select(gate => $"ALTER TABLE {table} DISABLE TRIGGER {gate}; "))
            + $"UPDATE {table} SET {parts[2]} = @text; " + string.Concat(gates.Select(gate => $"ALTER TABLE {table} ENABLE ALWAYS TRIGGER {gate}; "));
        await world.Database.ExecuteAsSuperuserAsync(statement, ("text", clear));
    }
}
