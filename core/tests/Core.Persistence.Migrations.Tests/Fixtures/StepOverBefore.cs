using Core.Persistence.Migrations;

namespace Core.Persistence.Tests.Fixtures;

/// <summary>A step applied over a database that already holds what was written before it.</summary>
internal static class StepOverBefore
{
    /// <summary>Writes as the superuser over the steps before the one named, applies the rest, and asserts that the step was applied and that what is read stays as it was.</summary>
    /// <param name="database">The database, still without any step.</param>
    /// <param name="name">The name of the step.</param>
    /// <param name="written">What is written before the step.</param>
    /// <param name="everything">The statement that reads what was written.</param>
    public static async Task AssertChangesNothingAsync(ScratchDatabase database, string name, string written, string everything)
    {
        var steps = EmbeddedMigrations.Load();
        var added = steps.Single(step => step.Name == name);
        _ = await database.MigrateAsync([.. steps.Where(step => step.Version < added.Version)]);
        await database.ExecuteAsSuperuserAsync(written);
        var before = await SuperuserReading.TextAsync(database, everything);

        var result = await database.MigrateAsync(steps);

        Assert.Equal((MigrationOutcome.Applied, true), (result.Outcome, result.Applied.Contains(name)));
        Assert.Equal(Assert.IsType<string>(before), await SuperuserReading.TextAsync(database, everything));
    }
}
