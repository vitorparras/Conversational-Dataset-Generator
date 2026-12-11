using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace Core.Tests.Architecture.CodeRules;

/// <summary>The configs a production project is given are the root one and the SDK's, and none of them lowers a diagnostic, in bulk or by id, or marks a source as generated.</summary>
internal static partial class AnalyzerConfigRules
{
    private const string GeneratedCodeKey = "generated_code";

    /// <summary>Diagnostics the SDK's analysis level switches off, each named with the reason.</summary>
    private static readonly string[] SdkSwitchedOff =
    [
        "CA1516", // the "all" level file of the SDK carries it switched off
    ];

    public static IEnumerable<Violation> CheckConfigFiles(CompilerInvocation invocation, RootConfig root) =>
        invocation.AnalyzerConfigPaths
            .Where(path => !IsRootConfig(path, root) && !IsSdkGlobalConfig(path) && !IsBuildEditorConfig(path, invocation))
            .Select(path => new Violation(path, 1, "a config the compiler is given is neither the root config nor one the SDK brings"));

    /// <summary>The SDK's config that turns on every security rule, of the security category or of the whole level, is among the ones the compiler is given.</summary>
    public static IEnumerable<Violation> CheckEverySecurityRule(CompilerInvocation invocation) =>
        invocation.AnalyzerConfigPaths.Any(path => EverySecurityRuleFile().IsMatch(Path.GetFileName(path)) && path.StartsWith(ToolLocations.DotnetRoot, StringComparison.OrdinalIgnoreCase))
            ? []
            : [new Violation(invocation.ProjectPath, 1, "the compiler is given no config of the SDK that turns on every security rule")];

    public static IEnumerable<Violation> CheckEffectiveSeverities(CompilerInvocation invocation, RootConfig root)
    {
        var exclusions = RootExclusions.Read(root);
        return invocation.Sources
            .SelectMany(source => JudgeSource(invocation, exclusions, source))
            .GroupBy(violation => violation.Message)
            .Select(group => group.First());
    }

    private static IEnumerable<Violation> JudgeSource(CompilerInvocation invocation, RootExclusions exclusions, string source)
    {
        var section = invocation.ConfigSet.GetOptionsForSourcePath(source);
        var global = invocation.ConfigSet.GlobalConfigOptions;
        var lowered = section.TreeOptions.Concat(global.TreeOptions);
        return BulkSeverities(source, section.AnalyzerOptions).Concat(BulkSeverities(source, global.AnalyzerOptions))
            .Concat(GeneratedCodeMarks(source, section.AnalyzerOptions)).Concat(GeneratedCodeMarks(source, global.AnalyzerOptions))
            .Concat(lowered.Where(entry => IsLowering(entry.Value) && !IsAllowedOff(entry.Key.ToUpperInvariant(), exclusions, source))
                .Select(entry => new Violation(source, 1, $"{entry.Key.ToUpperInvariant()} reaches the compiler as {entry.Value}; only a rule the root config switches off with a reason may")));
    }

    private static IEnumerable<Violation> BulkSeverities(string source, IReadOnlyDictionary<string, string> options) =>
        options.Where(pair => BulkKey().IsMatch(pair.Key) && !string.Equals(pair.Value, "error", StringComparison.OrdinalIgnoreCase))
            .Select(pair => new Violation(source, 1, $"{pair.Key} = {pair.Value} sets the severity of a whole set of diagnostics below error"));

    private static IEnumerable<Violation> GeneratedCodeMarks(string source, IReadOnlyDictionary<string, string> options) =>
        options.Where(pair => pair.Key == GeneratedCodeKey)
            .Select(pair => new Violation(source, 1, $"{GeneratedCodeKey} = {pair.Value} decides whether the analyzers treat a source as generated"));

    private static bool IsLowering(ReportDiagnostic severity) =>
        severity is ReportDiagnostic.Suppress or ReportDiagnostic.Hidden or ReportDiagnostic.Info or ReportDiagnostic.Default;

    private static bool IsAllowedOff(string id, RootExclusions exclusions, string source) =>
        exclusions.Covers(id, source) || Array.IndexOf(SdkSwitchedOff, id) >= 0;

    private static bool IsRootConfig(string path, RootConfig root) => SamePaths.Are(path, root.Path);

    private static bool IsSdkGlobalConfig(string path) =>
        SdkLevelFile().IsMatch(Path.GetFileName(path)) && path.StartsWith(ToolLocations.DotnetRoot, StringComparison.OrdinalIgnoreCase);

    private static bool IsBuildEditorConfig(string path, CompilerInvocation invocation) =>
        SamePaths.Are(Path.GetDirectoryName(path) ?? string.Empty, invocation.IntermediateDirectory)
        && Path.GetFileName(path) == Path.GetFileNameWithoutExtension(invocation.ProjectPath) + ".GeneratedMSBuildEditorConfig.editorconfig";

    /// <summary>The recommended level, or a stricter one, and every security rule.</summary>
    [GeneratedRegex(@"^(analysislevel_\d+(_\d+)?_(recommended|all)|analysislevelsecurity_\d+(_\d+)?_all)\.globalconfig$")]
    private static partial Regex SdkLevelFile();

    [GeneratedRegex(@"^analysislevel(security)?_\d+(_\d+)?_all\.globalconfig$")]
    private static partial Regex EverySecurityRuleFile();

    [GeneratedRegex(@"^dotnet_analyzer_diagnostic\.(category-[^.]+\.)?severity$")]
    private static partial Regex BulkKey();
}
